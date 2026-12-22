namespace Sniplake.Core.Models;

/// <summary>
/// Who is saving documents right now: the person using the app (their profile name) or, in the MCP server, the
/// application that called it. The repositories sign every document they save with it (see <see cref="DocumentSignature"/>).
/// </summary>
public interface IDocumentAuthor
{
    /// <summary>The name to write; empty when the author has not given one (nothing is then recorded).</summary>
    string Name { get; }
}
