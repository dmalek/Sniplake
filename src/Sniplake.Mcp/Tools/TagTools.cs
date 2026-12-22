using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class TagTools
{
    private readonly McpContext _context;

    public TagTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "list_all_tags", ReadOnly = true)]
    [Description("Lists the tags in use in the documents of the focused project with their document count and last use, most used first. Use it to pick existing tags instead of inventing new ones.")]
    public async Task<string> ListAllTags(CancellationToken cancellationToken = default)
    {
        var services = (await _context.OpenAsync(cancellationToken)).RequireProject();
        await services.EnsureIndexAsync(cancellationToken);

        var root = services.Resolver.Root;
        var tags = services.Index.Documents
            .Select(n => n.Document)
            .Where(n => n.RelativePath is not null
                        && McpPathGuard.IsAllowedRelativePath(n.RelativePath)
                        && !McpPathGuard.HasReparsePoint(root, n.RelativePath))
            .SelectMany(n => n.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => (Tag: t.Trim(), n.Updated)))
            .GroupBy(x => x.Tag, StringComparer.OrdinalIgnoreCase)
            .Select(g => new { tag = g.First().Tag, documents = g.Count(), lastUsed = g.Max(x => x.Updated) })
            .OrderByDescending(t => t.documents)
            .ThenByDescending(t => t.lastUsed)
            .ThenBy(t => t.tag, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return ToolOutput.Json(new { total = tags.Count, tags });
    }
}
