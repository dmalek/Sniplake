using System.ComponentModel;
using ModelContextProtocol.Server;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class FolderTools
{
    private readonly McpContext _context;

    public FolderTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "list_folders", ReadOnly = true)]
    [Description("Lists folders with the number of documents directly in each and the template new ones get. The top level (the project itself) has an empty path. Lists the folders of the focused project.")]
    public async Task<string> ListFolders(
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var services = session.RequireProject();
        await services.EnsureIndexAsync(cancellationToken);

        var root = services.Resolver.Root;
        var counts = services.Index.Documents
            .Select(n => n.Document)
            .Where(n => n.RelativePath is not null)
            .GroupBy(n => n.FolderPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        // Narrowed focus: only the folder and the ones below it (no top level, which would hold the rest of the project).
        var scope = services.Narrowing;
        var paths = new List<string>();
        if (scope is null)
        {
            paths.Add(string.Empty);
        }
        paths.AddRange((await services.Folders.ListAsync(cancellationToken))
            .Where(f => McpPathGuard.IsAllowedRelativePath(f) && !McpPathGuard.HasReparsePoint(root, f)
                        && (scope is null || scope.AllowsFolder(f))));

        var folders = new List<object>();
        foreach (var path in paths)
        {
            var template = await services.Templates.GetForFolderAsync(services.TemplateKey(path), cancellationToken);
            folders.Add(new
            {
                path,
                documents = counts.GetValueOrDefault(path),
                template = template.Name,
            });
        }

        return ToolOutput.Json(new
        {
            project = services.Project,
            scope = scope?.Path,
            scopeDocument = scope is null
                ? null
                : scope.IsDocument
                    ? $"The focus is narrowed to the single document '{scope.Path}': there are no folders to list. Folders can still be created elsewhere in the project (create_folder)."
                    : $"Only the narrowed focus ({scope.Path}) and the folders below it are listed; the rest of the project cannot be read. Folders can still be created elsewhere in the project (create_folder).",
            folders,
        });
    }
}
