using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

/// <summary>Reads one document for a tool: every tool that opens a document by path goes through the same checks here.</summary>
public static class DocumentAccess
{
    private const string NotAllowed =
        "Path is not allowed. Only Markdown documents inside the focused project are available.";

    /// <exception cref="McpException">The path is not allowed, the document does not exist or its header is invalid.</exception>
    public static async Task<Document> LoadAsync(DocumentServices services, string? path, CancellationToken cancellationToken)
    {
        var relativePath = McpPathGuard.NormalizeDocumentPath(path);

        // Outside the narrowed focus is refused before anything is read, the same whether the document exists or not.
        if (services.Narrowing is { } scope && !scope.AllowsDocument(relativePath))
        {
            throw scope.Outside();
        }

        try
        {
            services.Resolver.ResolveFile(relativePath);
        }
        catch (ArgumentException)
        {
            throw new McpException(NotAllowed);
        }

        if (McpPathGuard.HasReparsePoint(services.Resolver.Root, relativePath))
        {
            throw new McpException(NotAllowed);
        }

        Document? document;
        try
        {
            document = await services.Repository.LoadAsync(relativePath, cancellationToken);
        }
        catch (DocumentFormatException ex)
        {
            throw new McpException($"The document cannot be read: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The message of such an exception names the file with its full path, which the assistant must never see.
            throw new McpException("The document cannot be read right now (file access problem). Try again later.");
        }

        return document ?? throw new McpException($"Document not found: {relativePath}. Use search_documents to find the path.");
    }
}
