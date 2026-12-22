using System.ComponentModel;
using ModelContextProtocol.Server;
using Sniplake.Core.Models;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class TemplateTools
{
    private static readonly string[] KnownPlaceholders = ["{{title}}", "{{now}}", "{{date}}", "{{folder}}", "{{content}}"];

    private readonly McpContext _context;

    public TemplateTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "list_templates", ReadOnly = true)]
    [Description("Lists templates: name and placeholders used. structured is true when it is more than just {{content}}; read such a template with get_template and save with create_document complete=true.")]
    public async Task<string> ListTemplates(CancellationToken cancellationToken = default)
    {
        var services = await _context.RequireServicesAsync(cancellationToken);
        var result = await services.Templates.ListAsync(cancellationToken);

        var templates = result.Templates.Select(template => new
        {
            name = template.Name,
            file = template.FileName,
            structured = template.IsStructured(),
            placeholders = PlaceholdersUsed(template),
        }).ToList();

        return ToolOutput.Json(new { templates });
    }

    internal static List<string> PlaceholdersUsed(DocumentTemplate template)
    {
        var text = template.Content;
        return KnownPlaceholders.Where(p => text.Contains(p, StringComparison.Ordinal)).ToList();
    }
}
