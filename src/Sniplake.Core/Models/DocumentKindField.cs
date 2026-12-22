using Sniplake.Core.Storage;

namespace Sniplake.Core.Models;

/// <summary>
/// The kind of a project document, kept in the reserved header field <see cref="FieldName"/> (the lower-case key of the kind, e.g.
/// <c>analysis</c>), like the id and the status. A kind is not tied to a folder: a document without a valid field has no kind. The
/// field is written when a document is created with a kind or the user chooses one. A document of a kind the project has turned off
/// keeps that kind.
/// </summary>
public static class DocumentKindField
{
    /// <summary>Reserved header field holding the kind; it is not shown as a normal field.</summary>
    public const string FieldName = "_kind";

    /// <summary>The kind written in the document's own field; null when it has no field or an unknown value.</summary>
    public static DocumentKind? Get(Document document) =>
        document.Fields.TryGetValue(FieldName, out var raw) && DocumentKinds.TryFromKey(raw?.ToString(), out var kind)
            ? kind
            : null;

    /// <summary>Writes the kind into the document's field; an existing field keeps its place, a new one goes right after the id and status fields.</summary>
    public static void Set(Document document, DocumentKind kind)
    {
        var key = DocumentKinds.Key(kind);
        if (document.Fields.ContainsKey(FieldName))
        {
            document.Fields[FieldName] = key;
            return;
        }

        var at = 0;
        foreach (var earlier in new[] { DocumentId.FieldName, DocumentStatusField.FieldName, DocumentStatusField.OutForFieldName, DocumentStatusField.OutToFieldName, DocumentStatusField.OutReturnFieldName })
        {
            if (document.Fields.ContainsKey(earlier))
            {
                at = document.Fields.IndexOf(earlier) + 1;
            }
        }

        document.Fields.Insert(at, FieldName, key);
    }

    /// <summary>Removes the field (the document has no kind then).</summary>
    public static void Clear(Document document) => document.Fields.Remove(FieldName);
}
