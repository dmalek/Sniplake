namespace Sniplake.Core.Models;

/// <summary>
/// Header keys the document itself uses. Every system key starts with an
/// underscore; other keys are the user's fields. Old files are not migrated by the app.
/// </summary>
public static class DocumentHeaderKeys
{
    public const string Title = "_title";
    public const string Tags = "_tags";
    public const string Created = "_created";
    public const string Updated = "_updated";
    public const string Flagged = "_flagged";

    /// <summary>Who created the document and who changed it last (see <see cref="DocumentSignature"/>); written only when known.</summary>
    public const string CreatedBy = "_createdBy";
    public const string UpdatedBy = "_updatedBy";

    /// <summary>
    /// Where a deleted document lived (<c>projects/MyProject/Plans/note.md</c>), for restoring it from the recycle bin.
    /// Written only into a document in the bin, never into a live one (the repository clears it on save).
    /// </summary>
    public const string Location = "_location";

    /// <summary>When a document was moved to a project's recycle bin (ISO date and time); written only into a document in the bin.</summary>
    public const string DeletedAt = "_deletedAt";

    /// <summary>Who made the change a version in a project's <c>.history</c> holds: <c>user</c>, <c>mcp</c> or <c>external</c>.</summary>
    public const string HistoryKind = "_historyKind";

    /// <summary>
    /// True for the keys a template may carry over into a document. The signature keys are not among them: they are given
    /// when a document is saved, never by a template.
    /// </summary>
    public static bool IsDocumentKey(string key) => key is Title or Tags or Created or Updated or Flagged;

    /// <summary>True for the keys of the signature (<see cref="CreatedBy"/>, <see cref="UpdatedBy"/>).</summary>
    public static bool IsSignatureKey(string key) => key is CreatedBy or UpdatedBy;
}
