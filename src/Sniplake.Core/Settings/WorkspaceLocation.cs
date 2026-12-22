using Sniplake.Core.Storage;

namespace Sniplake.Core.Settings;

/// <summary>What a folder looks like to someone who wants to use it as a workspace root.</summary>
public enum FolderState
{
    /// <summary>The folder does not exist yet.</summary>
    Missing,

    /// <summary>The folder exists and has nothing in it.</summary>
    Empty,

    /// <summary>The folder already has the structure of a workspace (projects, templates, ...).</summary>
    Workspace,

    /// <summary>The folder has other content and is not a workspace.</summary>
    NotEmpty,
}

/// <summary>Decides where a new workspace goes (a folder named after it inside a chosen parent) and how to treat an existing folder.</summary>
public static class WorkspaceLocation
{
    /// <summary>Turns a workspace name into a folder name: characters not allowed in a file name become "_", edges are trimmed.</summary>
    public static string ToFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars).Trim().TrimEnd('.', ' ');
    }

    /// <summary>The root folder of a new workspace: <paramref name="parent"/>\name. Empty when either part is unusable.</summary>
    public static string CombineForNew(string parent, string name)
    {
        parent = parent.Trim();
        var folder = ToFolderName(name);
        if (parent.Length == 0 || folder.Length == 0 || !Path.IsPathFullyQualified(parent))
        {
            return string.Empty;
        }

        return Path.Combine(parent, folder);
    }

    /// <summary>Classifies a folder: missing, empty, an existing workspace (any of the structure folders is present) or other content.</summary>
    public static FolderState Inspect(string path)
    {
        if (!Directory.Exists(path))
        {
            return FolderState.Missing;
        }

        if (File.Exists(Path.Combine(path, RootFolderService.WorkspaceFileName)))
        {
            return FolderState.Workspace;
        }

        // A workspace from before the marker file existed is recognised by its folders. Both are needed: a single generic name such as "templates" or "projects" also appears in ordinary folders (e.g. a user profile).
        if (Directory.Exists(Path.Combine(path, RootFolderService.TemplatesFolder))
            && Directory.Exists(Path.Combine(path, RootFolderService.ProjectsFolder)))
        {
            return FolderState.Workspace;
        }

        return Directory.EnumerateFileSystemEntries(path).Any() ? FolderState.NotEmpty : FolderState.Empty;
    }

    /// <summary>
    /// True when the folder is a workspace root or lies anywhere inside one: it is (or is under) the folder of a listed workspace,
    /// or it or one of its parents has the structure of a workspace. A new workspace must not be created there.
    /// </summary>
    public static bool IsInsideWorkspace(AppSettings settings, string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        foreach (var workspace in settings.Workspaces)
        {
            if (string.IsNullOrWhiteSpace(workspace.Path) || !Path.IsPathFullyQualified(workspace.Path))
            {
                continue;
            }

            var root = Path.GetFullPath(workspace.Path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (full.Equals(root, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        for (var dir = full; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            try
            {
                if (Inspect(dir) == FolderState.Workspace)
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // unreadable folder: cannot tell, keep looking higher up
            }
        }

        return false;
    }

    /// <summary>A name for a workspace taken from a folder, made unique among the existing workspaces ("Work", "Work 2", ...).</summary>
    public static string SuggestName(AppSettings settings, string folderPath, string? preferred = null)
    {
        var baseName = string.IsNullOrWhiteSpace(preferred) ? Path.GetFileName(folderPath.TrimEnd('\\', '/')) : preferred.Trim();
        if (baseName.Length == 0)
        {
            baseName = "Workspace";
        }

        var name = baseName;
        for (var i = 2; settings.Workspaces.Any(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
        {
            name = $"{baseName} {i}";
        }

        return name;
    }
}
