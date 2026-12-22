namespace Sniplake.Core.Models;

/// <summary>
/// How far the work has come in a set of documents (a project or a folder), by what <see cref="DocumentStatusField"/> calls finished (out
/// without a return), done (complete, waiting to go out) and in progress (draft, editing, out with a return); obsolete ones are counted apart.
/// </summary>
public sealed record WorkProgress(int Finished, int Done, int InProgress, int Obsolete)
{
    /// <summary>The documents the progress is about: everything but the obsolete ones.</summary>
    public int Total => Finished + Done + InProgress;

    /// <summary>Some went out for good and none is in progress (<see cref="DocumentStatusField.IsFinished(IEnumerable{Document})"/>).</summary>
    public bool IsFinished => Finished > 0 && InProgress == 0;

    /// <summary>Share of the documents that went out for good, 0-100; 0 when there are none.</summary>
    public int Percent => Total == 0 ? 0 : (int)Math.Round(100.0 * Finished / Total);
}

/// <summary>The progress of one folder of a project, by the documents lying directly in it (<see cref="Path"/> is empty for the project's own folder).</summary>
public sealed record FolderProgress(string Path, WorkProgress Progress);

/// <summary>A document handed off with an expected return, and since when it waits.</summary>
public sealed record AwaitedDocument(Document Document, int? DaysOut);

/// <summary>Numbers and lists for the overview page of a project; a view, nothing is stored.</summary>
public static class ProjectOverview
{
    /// <summary>The progress of a set of documents.</summary>
    public static WorkProgress Progress(IEnumerable<Document> documents)
    {
        int finished = 0, done = 0, inProgress = 0, obsolete = 0;
        foreach (var document in documents)
        {
            if (DocumentStatusField.Get(document) == DocumentStatus.Obsolete)
            {
                obsolete++;
            }
            else if (DocumentStatusField.IsFinished(document))
            {
                finished++;
            }
            else if (DocumentStatusField.IsInProgress(document))
            {
                inProgress++;
            }
            else
            {
                done++; // the status Done
            }
        }

        return new WorkProgress(finished, done, inProgress, obsolete);
    }

    /// <summary>
    /// One row per folder of the project that holds documents directly (the project's own folder first, as <c>Path</c> empty),
    /// in natural order of the path. <paramref name="documents"/> are the documents of the project (see <see cref="ProjectDocumentCounts.DocumentsOf"/>).
    /// </summary>
    public static IReadOnlyList<FolderProgress> Folders(IEnumerable<Document> documents, string project) =>
        documents
            .GroupBy(d => RelativeFolder(d.FolderPath, project), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key.Length == 0 ? 0 : 1)
            .ThenBy(g => g.Key, Search.NaturalStringComparer.Instance)
            .Select(g => new FolderProgress(g.Key, Progress(g)))
            .ToList();

    /// <summary>The documents handed off with an expected return, the longest waiting first.</summary>
    public static IReadOnlyList<AwaitedDocument> AwaitingReturn(IEnumerable<Document> documents, DateTime now) =>
        documents
            .Where(d => DocumentStatusField.Get(d) == DocumentStatus.Out && DocumentStatusField.GetExpectReturn(d))
            .Select(d => new AwaitedDocument(d, DaysSince(d, now)))
            .OrderByDescending(a => a.DaysOut ?? -1)
            .ThenBy(a => a.Document.Title, Search.NaturalStringComparer.Instance)
            .ToList();

    /// <summary>The documents changed last (obsolete ones left out), newest first.</summary>
    public static IReadOnlyList<Document> RecentlyChanged(IEnumerable<Document> documents, int count) =>
        documents
            .Where(d => DocumentStatusField.Get(d) != DocumentStatus.Obsolete && (d.Updated ?? d.Created) is not null)
            .OrderByDescending(d => d.Updated ?? d.Created)
            .Take(count)
            .ToList();

    /// <summary>Drafts and documents being edited that were not changed for at least <paramref name="thresholdDays"/> days, the longest untouched first.</summary>
    public static IReadOnlyList<Document> Forgotten(IEnumerable<Document> documents, DateTime now, int thresholdDays) =>
        documents
            .Select(d => (Document: d, Days: DocumentStatusField.StaleDays(d, now, thresholdDays)))
            .Where(x => x.Days is not null)
            .OrderByDescending(x => x.Days)
            .Select(x => x.Document)
            .ToList();

    /// <summary>The folder path below the project ("" for the project's own folder).</summary>
    public static string RelativeFolder(string folderPath, string project) =>
        folderPath.Length <= project.Length ? string.Empty : folderPath[(project.Length + 1)..];

    private static int? DaysSince(Document document, DateTime now) =>
        (document.Updated ?? document.Created) is { } changed ? Math.Max(0, (int)Math.Floor((now - changed).TotalDays)) : null;
}
