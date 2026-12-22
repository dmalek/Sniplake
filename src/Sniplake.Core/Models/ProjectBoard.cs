namespace Sniplake.Core.Models;

/// <summary>
/// One column of the board under the workflow strip: a status (documents of a kind) or a purpose of a hand-off (out documents).
/// <see cref="Purpose"/> is "" for the out documents without a purpose.
/// </summary>
public sealed record BoardColumn(DocumentStatus? Status, string? Purpose, IReadOnlyList<Document> Documents);

/// <summary>The board of the dashboard: the documents of the selected process in columns; a view, nothing is stored.</summary>
public static class ProjectBoard
{
    /// <summary>The statuses that have a column for a document kind: Out is the last one (only documents expecting a return, the rest are closed); Obsolete is left out.</summary>
    public static IReadOnlyList<DocumentStatus> KindStatuses { get; } = [DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out];

    /// <summary>The columns of the board: <see cref="KindStatuses"/>, and Obsolete after them while closed documents are shown.</summary>
    private static IEnumerable<DocumentStatus> Statuses(Storage.ProjectInfo? info, bool includeClosed) =>
        KindStatuses.Concat(includeClosed ? [DocumentStatus.Obsolete] : []).Where(status => ProjectStatuses.IsEnabled(info, status));

    /// <summary>The documents of one kind in a column per status the project uses (Draft, Editing, Done, and Out for those handed off with a return), in the order of the document list (natural order by title).</summary>
    /// <param name="documents">Documents of the project (see <see cref="ProjectDocumentCounts.DocumentsOf"/>).</param>
    /// <param name="includeClosed">Closed documents are shown too, the obsolete ones in a column of their own (when the project uses that status).</param>
    public static IReadOnlyList<BoardColumn> ForKind(IEnumerable<Document> documents, string project, Storage.ProjectInfo? info, Storage.DocumentKind kind, bool includeClosed = false)
    {
        var ofKind = documents.Where(d => (includeClosed || !DocumentStatusField.IsClosed(d)) && DocumentKindField.Get(d) == kind).ToList();
        return Statuses(info, includeClosed)
            .Select(status => new BoardColumn(status, null, InListOrder(ofKind.Where(d => DocumentStatusField.Get(d) == status))))
            .ToList();
    }

    /// <summary>The documents of every kind (and those without one) in a column per status the project uses, like <see cref="ForKind"/>.</summary>
    public static IReadOnlyList<BoardColumn> ForAll(IEnumerable<Document> documents, Storage.ProjectInfo? info, bool includeClosed = false)
    {
        var active = documents.Where(d => includeClosed || !DocumentStatusField.IsClosed(d)).ToList();
        return Statuses(info, includeClosed)
            .Select(status => new BoardColumn(status, null, InListOrder(active.Where(d => DocumentStatusField.Get(d) == status))))
            .ToList();
    }

    /// <summary>The active out documents (those expecting a return) in a column per purpose (those without a purpose last), in the order of the document list (natural order by title).</summary>
    public static IReadOnlyList<BoardColumn> ForOut(IEnumerable<Document> documents) =>
        documents.Where(d => DocumentStatusField.Get(d) == DocumentStatus.Out && !DocumentStatusField.IsClosed(d))
            .GroupBy(d => DocumentStatusField.GetOutFor(d) ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new BoardColumn(null, g.Key, InListOrder(g)))
            .ToList();

    private static IReadOnlyList<Document> InListOrder(IEnumerable<Document> documents) =>
        documents.OrderBy(n => n.Title, Search.NaturalStringComparer.Instance).ToList();
}
