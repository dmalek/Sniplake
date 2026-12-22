namespace Sniplake.Core.Models;

/// <summary>
/// The identity of a document: a GUID kept in the reserved header field <see cref="FieldName"/>, like the field definitions and the default field. It is given when the document is first saved, stays the
/// same when the document is renamed or moved (also between folders and projects) and is what an export and
/// import can use to recognise a document. It is not shown as a normal field and is never copied from a template.
/// </summary>
public static class DocumentId
{
    /// <summary>Reserved header field holding the id; it is not shown as a normal field.</summary>
    public const string FieldName = "_id";

    /// <summary>The id of the document, or null if it has none yet (a document saved before ids existed).</summary>
    public static string? Get(Document document) =>
        document.Fields.TryGetValue(FieldName, out var raw) && raw?.ToString()?.Trim() is { Length: > 0 } id ? id : null;

    /// <summary>
    /// Gives the document an id if it has none and returns it. The field goes first among the custom fields, so the
    /// header reads title, tags, dates, id, and then the fields the user sees.
    /// </summary>
    public static string Ensure(Document document)
    {
        if (Get(document) is { } existing)
        {
            return existing;
        }

        var id = Guid.CreateVersion7().ToString();
        document.Fields.Remove(FieldName); // an empty value is replaced, not duplicated
        document.Fields.Insert(0, FieldName, id);
        return id;
    }

    /// <summary>Gives the document a new id; for a copy that lives next to the original.</summary>
    public static string Renew(Document document)
    {
        document.Fields.Remove(FieldName);
        return Ensure(document);
    }
}
