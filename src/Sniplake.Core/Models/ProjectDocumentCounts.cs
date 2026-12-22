namespace Sniplake.Core.Models;

/// <summary>How many documents of a project have one status.</summary>
public sealed record StatusCount(DocumentStatus Status, int Count);

/// <summary>How many documents of a project are of one kind.</summary>
public sealed record KindCount(Storage.DocumentKind Kind, int Count);

/// <summary>
/// How many documents belong to one process of the project's workflow: a document kind, or (<see cref="Kind"/> null) the
/// documents handed off (status Out).
/// </summary>
public sealed record ProcessCount(Storage.DocumentKind? Kind, int Count);

/// <summary>Numbers about the documents of one project (the cards of its dashboard); a view, nothing is stored.</summary>
public static class ProjectDocumentCounts
{
    /// <summary>The documents of a project: everything in <c>projects/</c> in its folder or below it, whatever the kind.</summary>
    public static IEnumerable<Document> DocumentsOf(IEnumerable<Document> documents, string project) =>
        documents.Where(n => n.FolderPath.Equals(project, StringComparison.OrdinalIgnoreCase)
                          || n.FolderPath.StartsWith(project + "/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The number of active documents per kind for the kinds the project uses (the enabled ones in the order the user chose), zero
    /// included. Closed documents (obsolete, out without a return) are not counted. A document's kind is its own <c>_kind</c>; a
    /// document without one belongs to no kind and is not counted.
    /// </summary>
    /// <param name="documents">Documents of the project (see <see cref="DocumentsOf"/>).</param>
    /// <param name="project">Name of the project (its folder in <c>projects/</c>).</param>
    /// <param name="info">The project's <c>.sniplake-project.json</c>, or null when it has none (no kinds then).</param>
    public static IReadOnlyList<KindCount> ByKind(IEnumerable<Document> documents, string project, Storage.ProjectInfo? info)
    {
        var kinds = Storage.ProjectKinds.Enabled(info);
        var counts = kinds.ToDictionary(k => k, _ => 0);
        foreach (var document in documents.Where(d => !DocumentStatusField.IsClosed(d)))
        {
            if (DocumentKindField.Get(document) is { } kind && counts.ContainsKey(kind))
            {
                counts[kind]++;
            }
        }

        return kinds.Select(k => new KindCount(k, counts[k])).ToList();
    }

    /// <summary>
    /// The processes of the project's workflow with their document counts: the kinds the project uses (as <see cref="ByKind"/>),
    /// then the active documents that are out (expecting a return). Closed documents are not counted anywhere.
    /// </summary>
    public static IReadOnlyList<ProcessCount> ByProcess(IEnumerable<Document> documents, string project, Storage.ProjectInfo? info)
    {
        var list = documents.ToList();
        var processes = ByKind(list, project, info).Select(k => new ProcessCount(k.Kind, k.Count)).ToList();
        if (ProjectStatuses.IsEnabled(info, DocumentStatus.Out)) // a project that does not hand documents off has no such process
        {
            processes.Add(new ProcessCount(null, list.Count(d => DocumentStatusField.Get(d) == DocumentStatus.Out && !DocumentStatusField.IsClosed(d))));
        }

        return processes;
    }

    /// <summary>The statuses listed under the "By status" node of a project; <see cref="DocumentStatus.Out"/> has a node of its own.</summary>
    public static IReadOnlyList<DocumentStatus> ListedStatuses { get; } =
        [DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Obsolete];

    /// <summary>The documents that have the given status.</summary>
    public static IEnumerable<Document> WithStatus(IEnumerable<Document> documents, DocumentStatus status) =>
        documents.Where(d => DocumentStatusField.Get(d) == status);

    /// <summary>
    /// The number of documents per status, one entry for each of the five statuses (zero included) in their natural order
    /// (draft, editing, done, out, obsolete). Closed documents (obsolete, out without a return) are counted too: the card
    /// shows what is in the project, not what is open.
    /// </summary>
    public static IReadOnlyList<StatusCount> ByStatus(IEnumerable<Document> documents)
    {
        var counts = Enum.GetValues<DocumentStatus>().ToDictionary(s => s, _ => 0);
        foreach (var document in documents)
        {
            counts[DocumentStatusField.Get(document)]++;
        }

        return counts.Select(c => new StatusCount(c.Key, c.Value)).ToList();
    }
}
