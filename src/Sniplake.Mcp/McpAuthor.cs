using Sniplake.Core.Models;

namespace Sniplake.Mcp;

/// <summary>
/// Whom the server signs the documents it writes with: the application on the other end of the protocol (the client name it
/// gave when connecting, for example "claude-code"), with the profile name of the person it works for when there is one
/// ("Dalibor (via claude-code)"). The client always stays in the signature, so what an assistant wrote is never left
/// looking like what the person wrote. A client that gives no name is signed as <see cref="UnknownClient"/>.
/// </summary>
public sealed class McpAuthor : IDocumentAuthor
{
    public const string UnknownClient = "MCP client";

    private volatile string _client = UnknownClient;
    private volatile string _person = string.Empty;

    private volatile bool _importing;

    public string Name => (_person.Length, _importing) switch
    {
        (> 0, false) => $"{_person} (via {_client})",
        (> 0, true) => $"{_person} (via {_client}, import)",
        (_, false) => _client,
        (_, true) => $"{_client} (import)",
    };

    /// <summary>While the scope is open the documents saved are signed as imported by the client ("claude-code (import)").</summary>
    public IDisposable ForImport()
    {
        _importing = true;
        return new ImportScope(this);
    }

    private sealed class ImportScope(McpAuthor author) : IDisposable
    {
        public void Dispose() => author._importing = false;
    }

    /// <summary>Takes the profile name from settings.json (read only); empty when the person gave none.</summary>
    public void SetPerson(string? personName) => _person = DocumentSignature.Clean(personName);

    /// <summary>Takes the name of the connected client (as sent in the protocol's client info).</summary>
    public void SetClient(string? clientName)
    {
        var cleaned = DocumentSignature.Clean(clientName);
        _client = cleaned.Length > 0 ? cleaned : UnknownClient;
    }
}
