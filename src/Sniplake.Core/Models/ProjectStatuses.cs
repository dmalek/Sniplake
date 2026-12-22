using Sniplake.Core.Storage;

namespace Sniplake.Core.Models;

/// <summary>
/// Which document statuses a project uses. The choice is kept in the project's <c>.sniplake-project.json</c> (<c>statuses</c>, the keys of
/// the turned-on statuses); without it every status is on. Editing and Done are always on. The order is always the natural one
/// (draft, editing, done, out, obsolete) and the status a new document starts with is the first one that is on.
/// </summary>
public static class ProjectStatuses
{
    /// <summary>Every status in its natural order.</summary>
    public static IReadOnlyList<DocumentStatus> All { get; } =
        [DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out, DocumentStatus.Obsolete];

    /// <summary>True for the statuses no project can turn off (Editing and Done).</summary>
    public static bool IsRequired(DocumentStatus status) => status is DocumentStatus.Editing or DocumentStatus.Done;

    /// <summary>The statuses the project uses, in their natural order; all of them when the project has no choice saved (or no file).</summary>
    public static IReadOnlyList<DocumentStatus> EnabledOf(ProjectInfo? info)
    {
        if (info?.Statuses is not { } keys)
        {
            return All;
        }

        return All.Where(s => IsRequired(s) || keys.Any(k => DocumentStatusField.TryParse(k, out var parsed) && parsed == s)).ToList();
    }

    /// <summary>Whether the project uses the status.</summary>
    public static bool IsEnabled(ProjectInfo? info, DocumentStatus status) => EnabledOf(info).Contains(status);

    /// <summary>The status a new document of the project starts with: the first one that is on (Draft, or Editing when Draft is off).</summary>
    public static DocumentStatus DefaultOf(ProjectInfo? info) => EnabledOf(info)[0];

    /// <summary>
    /// The value to save in <see cref="ProjectInfo.Statuses"/> for the given statuses: null when all are on (nothing is stored then),
    /// otherwise their keys. Editing and Done are added if missing.
    /// </summary>
    public static List<string>? ToSetting(IEnumerable<DocumentStatus> enabled)
    {
        var set = enabled.ToHashSet();
        var list = All.Where(s => IsRequired(s) || set.Contains(s)).ToList();
        return list.Count == All.Count ? null : list.Select(DocumentStatusField.Key).ToList();
    }

    /// <summary>
    /// Gives a new project document the status it starts with, if that is not Draft (a document without the field is a draft, so
    /// Draft is never written).
    /// </summary>
    public static void ApplyDefault(Document document, ProjectInfo? info)
    {
        if (DefaultOf(info) is var status and not DocumentStatus.Draft)
        {
            DocumentStatusField.Set(document, status);
        }
    }

    /// <summary>The project a folder of <c>projects/</c> belongs to (its first segment), or null for the top level.</summary>
    public static string? ProjectOf(string folderPath)
    {
        var normalized = folderPath.Replace('\\', '/').Trim('/');
        if (normalized.Length == 0)
        {
            return null;
        }

        var slash = normalized.IndexOf('/');
        return slash < 0 ? normalized : normalized[..slash];
    }

    /// <summary>The first status of the project other than <paramref name="status"/> (the natural suggestion to move documents to).</summary>
    public static DocumentStatus? FallbackFor(ProjectInfo? info, DocumentStatus status) =>
        EnabledOf(info).Where(s => s != status).Cast<DocumentStatus?>().FirstOrDefault();
}
