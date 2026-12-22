using Sniplake.Core.Markdown.Editing;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Maintenance;

/// <summary>What a maintenance category collects.</summary>
public enum MaintenanceCategoryId
{
    /// <summary>Documents with status Obsolete.</summary>
    Obsolete,

    /// <summary>Documents handed off (Out) that are not expected back.</summary>
    OutClosed,

    /// <summary>Documents with status Done.</summary>
    DoneOld,

    /// <summary>Items in the recycle bin of the project (emptying it is always for good).</summary>
    RecycleBin,
}

/// <summary>Things worth a look before a document is removed.</summary>
[Flags]
public enum MaintenanceWarning
{
    None = 0,

    /// <summary>The document has a working link for sharing in the network.</summary>
    Shared = 1,

    /// <summary>Another document links to it.</summary>
    LinkedFrom = 2,

}

/// <summary>One document (or bin item) offered for removal.</summary>
/// <param name="Path">Path relative to <c>projects/</c>; for a bin item the original location.</param>
/// <param name="BinId">Set only for an item of the recycle bin.</param>
public sealed record MaintenanceItem(
    string Title, string Path, DocumentStatus? Status, int AgeDays, MaintenanceWarning Warnings, string? BinId = null);

/// <summary>A group of candidates with the number of days it was asked for.</summary>
public sealed record MaintenanceCategory(
    MaintenanceCategoryId Id, int Days, bool SelectedByDefault, IReadOnlyList<MaintenanceItem> Items);

/// <summary>
/// Chooses the documents of a project that maintenance offers for removal. Only a closed or finished document can be a
/// candidate, never Draft, Editing or an Out document that is expected back; age counts from the last change. Nothing
/// here changes anything: the user picks what goes.
/// </summary>
public static class MaintenanceCandidates
{
    public const int DefaultObsoleteDays = 90;
    public const int DefaultOutDays = 90;
    public const int DefaultDoneDays = DocumentStatusField.DefaultStaleDays;
    public const int DefaultBinDays = 30;

    /// <summary>The days a category starts with.</summary>
    public static int DefaultDays(MaintenanceCategoryId id) => id switch
    {
        MaintenanceCategoryId.Obsolete => DefaultObsoleteDays,
        MaintenanceCategoryId.OutClosed => DefaultOutDays,
        MaintenanceCategoryId.DoneOld => DefaultDoneDays,
        _ => DefaultBinDays,
    };

    /// <summary>Whether the category is ticked when the dialog opens (what is closed already; Done and the bin are the user's choice).</summary>
    public static bool SelectedByDefault(MaintenanceCategoryId id) =>
        id is MaintenanceCategoryId.Obsolete or MaintenanceCategoryId.OutClosed;

    /// <summary>The category a document belongs to, or null when maintenance never offers it (Draft, Editing, Out with a return).</summary>
    public static MaintenanceCategoryId? CategoryOf(Document document) => DocumentStatusField.Get(document) switch
    {
        DocumentStatus.Obsolete => MaintenanceCategoryId.Obsolete,
        DocumentStatus.Done => MaintenanceCategoryId.DoneOld,
        DocumentStatus.Out when !DocumentStatusField.GetExpectReturn(document) => MaintenanceCategoryId.OutClosed,
        _ => null,
    };

    /// <summary>Whether the document is still a candidate of the category for that many days (used again right before removing).</summary>
    public static bool Qualifies(Document document, MaintenanceCategoryId category, int days, DateTime now) =>
        category != MaintenanceCategoryId.RecycleBin
        && CategoryOf(document) == category
        && AgeDays(document, now) is { } age
        && age >= days;

    /// <summary>
    /// The three document categories of a project, in the order Obsolete, Out, Done; a category with no candidates is kept (empty).
    /// </summary>
    /// <param name="allDocuments">Every document of the index; the documents of the project and the documents that may link to them.</param>
    /// <param name="days">Days per category; a missing one takes its default.</param>
    /// <param name="isShared">Whether a project document (path relative to <c>projects/</c>) has a sharing link.</param>
    public static IReadOnlyList<MaintenanceCategory> ForProject(
        IReadOnlyCollection<Document> allDocuments,
        string project,
        IReadOnlyDictionary<MaintenanceCategoryId, int> days,
        DateTime now,
        Func<string, bool> isShared)
    {
        var documents = ProjectDocumentCounts.DocumentsOf(allDocuments, project).ToList();
        MaintenanceCategoryId[] order = [MaintenanceCategoryId.Obsolete, MaintenanceCategoryId.OutClosed, MaintenanceCategoryId.DoneOld];

        return order.Select(id =>
        {
            var threshold = days.TryGetValue(id, out var d) ? d : DefaultDays(id);
            var items = documents
                .Where(n => Qualifies(n, id, threshold, now))
                .OrderByDescending(n => AgeDays(n, now))
                .Select(n => new MaintenanceItem(n.Title, n.RelativePath!, DocumentStatusField.Get(n), AgeDays(n, now)!.Value, WarningsOf(n, allDocuments, isShared)))
                .ToList();
            return new MaintenanceCategory(id, threshold, SelectedByDefault(id), items);
        }).ToList();
    }

    /// <summary>The recycle bin category: what has been in the bin of the project for at least <paramref name="days"/> days.</summary>
    public static MaintenanceCategory ForBin(IReadOnlyList<BinItem> binItems, int days, DateTime now)
    {
        var items = binItems
            .Where(b => b.DeletedAt is { } at && (now - at).TotalDays >= days)
            .OrderBy(b => b.DeletedAt)
            .Select(b => new MaintenanceItem(b.Title, b.Location, null, (int)Math.Floor((now - b.DeletedAt!.Value).TotalDays), MaintenanceWarning.None, b.BinId))
            .ToList();
        return new MaintenanceCategory(MaintenanceCategoryId.RecycleBin, days, SelectedByDefault(MaintenanceCategoryId.RecycleBin), items);
    }

    /// <summary>Whole days since the last change; null when the document has no date at all.</summary>
    public static int? AgeDays(Document document, DateTime now)
    {
        var changed = document.Updated ?? document.Created ?? document.FileLastWriteUtc?.ToLocalTime();
        return changed is null ? null : Math.Max(0, (int)Math.Floor((now - changed.Value).TotalDays));
    }

    private static MaintenanceWarning WarningsOf(Document document, IReadOnlyCollection<Document> allDocuments, Func<string, bool> isShared)
    {
        var path = document.RelativePath!;
        var warnings = MaintenanceWarning.None;
        if (isShared(path))
        {
            warnings |= MaintenanceWarning.Shared;
        }

        if (allDocuments.Any(other => other.RelativePath is { } from
                                  && !from.Equals(path, StringComparison.OrdinalIgnoreCase)
                                  && DocumentLinkMatcher.LinksTo(other.Content, from, path)))
        {
            warnings |= MaintenanceWarning.LinkedFrom;
        }

        return warnings;
    }
}
