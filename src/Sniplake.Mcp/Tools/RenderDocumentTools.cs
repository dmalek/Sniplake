using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Models;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class RenderDocumentTools
{
    private const int MaxValues = 100;
    private const int MaxValueChars = 10_000;

    private readonly McpContext _context;

    public RenderDocumentTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "render_document", ReadOnly = true)]
    [Description("Fills the {{placeholders}} of a document and returns the finished text as Sniplake would copy it (a single code block gives only the code). "
                 + "If a value is missing nothing is filled in and the missing names are listed: ask the user. Nothing is stored.")]
    public async Task<string> RenderDocument(
        [Description("Path as returned by search_documents.")] string path,
        [Description("Values by placeholder name (case sensitive), e.g. {\"tablica\": \"Narudzbe\"}.")]
        Dictionary<string, string>? values = null,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var services = session.RequireProject();
        var document = await DocumentAccess.LoadAsync(services, path, cancellationToken);

        if (values is { Count: > MaxValues } || values?.Values.Any(v => v is { Length: > MaxValueChars }) == true)
        {
            throw new McpException($"Too many or too long values (at most {MaxValues} values of {MaxValueChars} characters).");
        }

        // The text Sniplake itself copies or pastes, so the result matches what the user copies.
        var text = DocumentCopyText.Get(document);
        var placeholders = TextPlaceholders.Extract(text);

        var provided = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in values ?? [])
        {
            provided[name] = value ?? string.Empty;
        }

        var missing = placeholders.Where(name => !provided.ContainsKey(name)).ToList();
        var unused = provided.Keys.Where(name => !placeholders.Contains(name, StringComparer.Ordinal)).ToList();

        if (missing.Count > 0)
        {
            return ToolOutput.Json(new
            {
                path = document.RelativePath,
                complete = false,
                missing,
                placeholders,
                unusedValues = unused.Count == 0 ? null : unused,
                message = "Some placeholders have no value. Ask the user for them and call render_document again.",
            });
        }

        var rendered = TextPlaceholders.Apply(text, provided);
        if (rendered.Length > ToolOutput.MaxContentChars)
        {
            throw new McpException("The finished text is too long to return.");
        }

        return ToolOutput.Json(new
        {
            path = document.RelativePath,
            complete = true,
            placeholders,
            unusedValues = unused.Count == 0 ? null : unused,
            text = rendered,
            notice = ToolOutput.UntrustedNotice,
        });
    }
}
