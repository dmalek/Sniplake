using Sniplake.Core.Storage;

namespace Sniplake.Mcp;

/// <summary>
/// Which project the assistant sees the documents of. <see cref="Locked"/>: the user locked it in Sniplake and the assistant
/// cannot change it. Otherwise the assistant chooses with <c>focus_project</c>. <see cref="Project"/> is the project in use,
/// or null when there is none (not chosen yet, or the folder is gone); <see cref="Notice"/> explains what the assistant has to
/// know, e.g. that the focus was lost. <see cref="Scope"/> is the folder or document inside the project the user narrowed
/// the focus to (only with a locked focus), or null for the whole project.
/// </summary>
public sealed record ProjectFocusState(bool Locked, string? Project, string? Notice, FocusScope? Scope = null)
{
    public static ProjectFocusState None { get; } = new(false, null, null);

    public string Mode => Locked ? "locked" : "free";
}

/// <summary>The projects of a workspace as the server offers them (see <see cref="ProjectCatalog"/>).</summary>
public static class McpProjects
{
    /// <summary>A project name is one plain folder name, never a path.</summary>
    public static bool IsValidName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.StartsWith('.'))
        {
            return false;
        }

        return !name.Contains('/') && !name.Contains('\\') && McpPathGuard.IsAllowedRelativePath(name);
    }

    /// <summary>
    /// Names of the projects, sorted, wherever their folders are. Projects that are links, hidden or have no valid name are not listed,
    /// and neither is one from elsewhere whose folder is gone.
    /// </summary>
    public static IReadOnlyList<string> List(RootFolderPaths paths) =>
        new ProjectCatalog(paths).List()
            .Where(p => IsValidName(p.Name) && IsServable(paths, p))
            .Select(p => p.Name)
            .ToList();

    /// <summary>The name as it is written on disk (letter case), or null when there is no such project.</summary>
    public static string? Find(RootFolderPaths paths, string? name) =>
        IsValidName(name?.Trim())
            ? List(paths).FirstOrDefault(p => p.Equals(name!.Trim(), StringComparison.CurrentCultureIgnoreCase))
            : null;

    private static bool IsServable(RootFolderPaths paths, Project project)
    {
        if (!project.Enabled)
        {
            return false; // the user switched it off
        }

        if (project.InWorkspace)
        {
            return !McpPathGuard.HasReparsePoint(paths.Projects, project.Name);
        }

        // The folder is the one the user registered; it must exist and, like any project folder, not be a link.
        var parent = Path.GetDirectoryName(project.Folder);
        return project.Exists && parent is not null && !McpPathGuard.HasReparsePoint(parent, Path.GetFileName(project.Folder));
    }
}
