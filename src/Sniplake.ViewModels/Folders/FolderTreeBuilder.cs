using Sniplake.Core.Localization;
using Sniplake.Core.Models;

namespace Sniplake.ViewModels.Folders;

/// <summary>Builds the folder trees from the sorted folder lists of the Core services (parents come before their subfolders).</summary>
public static class FolderTreeBuilder
{
    /// <summary>The projects: each first-level folder is a project, and every folder below it is a plain folder.</summary>
    public static IReadOnlyList<FolderNode> BuildProjects(IEnumerable<string> folders)
    {
        var roots = new List<FolderNode>();
        var byPath = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in folders)
        {
            var isProject = !path.Contains('/');
            Add(roots, byPath, path, new FolderNode(isProject ? FolderNodeKind.Project : FolderNodeKind.Folder, isProject ? path : NameOf(path), path));
        }

        return roots;
    }

    /// <summary>The projects under one "Projects" node (its path is empty: it is not a folder).</summary>
    public static IReadOnlyList<FolderNode> WithProjectsRoot(IReadOnlyList<FolderNode> projects, bool others = false)
    {
        // With a locked project shown above, this node holds the rest of the projects.
        var root = new FolderNode(FolderNodeKind.ProjectsRoot, Loc.T(others ? "tree.otherProjects" : "common.projects"), string.Empty);
        foreach (var project in projects)
        {
            root.Children.Add(project);
        }

        return [root];
    }

    /// <summary>
    /// Marks what the MCP server is locked to: the project, and the folder its focus is narrowed to; and says where the
    /// focus can be narrowed to (the locked project, or any project while none is locked).
    /// </summary>
    public static void ApplyFocus(IEnumerable<FolderNode> roots, string project, string scopePath)
    {
        var projectNodes = Flatten(roots).ToList();
        foreach (var node in projectNodes)
        {
            node.IsMcpFocus = project.Length > 0 && node.IsProject && node.Path.Equals(project, StringComparison.OrdinalIgnoreCase);
            node.HasMcpScope = node.IsMcpFocus && scopePath.Length > 0;
            node.IsMcpScope = node.Kind == FolderNodeKind.Folder && scopePath.Length > 0
                && node.Path.Equals(scopePath, StringComparison.OrdinalIgnoreCase);
            node.IsMcpScopePath = project.Length > 0 && scopePath.Length > 0
                && node.Kind == FolderNodeKind.Folder
                && scopePath.StartsWith(node.Path + "/", StringComparison.OrdinalIgnoreCase);
            node.CanSetScope = node.Kind == FolderNodeKind.Folder
                               && (project.Length == 0 || node.ProjectName.Equals(project, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Sets <see cref="FolderNode.DocumentCount"/> of every node: the documents that lie directly in its folder and pass
    /// <paramref name="counted"/> (the filter of the document list; without one, the closed documents are not counted).
    /// </summary>
    public static void CountDocuments(IEnumerable<FolderNode> roots, IEnumerable<Document> documents, Func<Document, bool>? counted = null)
    {
        counted ??= IsActive;
        var counts = documents
            .Where(counted)
            .GroupBy(document => document.FolderPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        foreach (var node in Flatten(roots))
        {
            node.DocumentCount = counts.GetValueOrDefault(node.Path);
        }
    }

    /// <summary>A document that is not closed (obsolete, or out and not expected back): what a count includes by default.</summary>
    public static bool IsActive(Document document) => !DocumentStatusField.IsClosed(document);

    /// <summary>
    /// Puts the virtual nodes into the projects that are on, like the Windows app: "General" first (the documents that lie directly
    /// in the project's own folder, so they are not lost between the folders; the count follows the filter of the list) and "Out for" last
    /// (every active document that is out and expected back, grouped by purpose; only while something is out). They are views.
    /// </summary>
    public static void AddVirtualNodes(IEnumerable<FolderNode> projects, IReadOnlyCollection<Document> documents, Func<Document, bool>? counted = null)
    {
        counted ??= IsActive;
        foreach (var project in projects.Where(p => p is { IsProject: true, IsDisabled: false }))
        {
            var own = documents.Where(d => d.FolderPath.Equals(project.Path, StringComparison.OrdinalIgnoreCase)).ToList();
            if (own.Count > 0)
            {
                project.Children.Insert(0, new FolderNode(FolderNodeKind.Unsorted, Loc.T("unsorted.node"), project.Path)
                {
                    DocumentCount = own.Count(counted),
                });
            }

            var outDocuments = OutDocuments(project.Path, documents);
            if (outDocuments.Count == 0)
            {
                continue;
            }

            var node = new FolderNode(FolderNodeKind.Out, Loc.T("out.node"), project.Path) { DocumentCount = outDocuments.Count };
            var purposes = outDocuments
                .GroupBy(d => DocumentStatusField.GetOutFor(d) ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(g => g.Key.Length == 0)
                .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase);
            foreach (var group in purposes)
            {
                node.Children.Add(new FolderNode(FolderNodeKind.OutGroup, group.Key.Length == 0 ? Loc.T("out.noPurpose") : group.Key, project.Path)
                {
                    OutPurpose = group.Key,
                    DocumentCount = group.Count(),
                });
            }

            project.Children.Add(node);
        }
    }

    /// <summary>The documents of a project (in any folder) that are out and expected back; the ones that went for good are closed.</summary>
    public static List<Document> OutDocuments(string project, IEnumerable<Document> documents) =>
        documents.Where(d => DocumentStatusField.Get(d) == DocumentStatus.Out && !DocumentStatusField.IsClosed(d)
                             && (d.FolderPath.Equals(project, StringComparison.OrdinalIgnoreCase)
                                 || d.FolderPath.StartsWith(project + "/", StringComparison.OrdinalIgnoreCase))).ToList();

    private static IEnumerable<FolderNode> Flatten(IEnumerable<FolderNode> nodes) =>
        nodes.SelectMany(node => new[] { node }.Concat(Flatten(node.Children)));

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static void Add(List<FolderNode> roots, Dictionary<string, FolderNode> byPath, string path, FolderNode node)
    {
        var slash = path.LastIndexOf('/');
        if (slash >= 0 && byPath.TryGetValue(path[..slash], out var parent))
        {
            parent.Children.Add(node);
        }
        else
        {
            roots.Add(node);
        }

        byPath[path] = node;
    }
}
