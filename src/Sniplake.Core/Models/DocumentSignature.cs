namespace Sniplake.Core.Models;

/// <summary>
/// Records who created a document and who saved it last. Done by the repositories at the moment they save, so every way a
/// document can be written (the editor, the MCP server) leaves the same trace.
/// </summary>
public static class DocumentSignature
{
    /// <summary>Names are short labels, not text; anything longer is cut.</summary>
    public const int MaxLength = 100;

    /// <summary>
    /// Sets <see cref="Document.UpdatedBy"/> to the author, and <see cref="Document.CreatedBy"/> too when the document is saved for
    /// the first time and carries no creator yet (a copy made by a move brings the original's creator, empty if unknown).
    /// A save by someone without a name clears <see cref="Document.UpdatedBy"/>, so a stale name never claims a later change.
    /// </summary>
    public static void Apply(Document document, IDocumentAuthor? author, bool isNew)
    {
        var name = Clean(author?.Name);
        if (isNew && document.CreatedBy is null)
        {
            document.CreatedBy = name;
        }
        document.UpdatedBy = name;
    }

    /// <summary>Trimmed, on one line, without control characters and no longer than <see cref="MaxLength"/>.</summary>
    public static string Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var cleaned = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length > MaxLength ? cleaned[..MaxLength].TrimEnd() : cleaned;
    }
}
