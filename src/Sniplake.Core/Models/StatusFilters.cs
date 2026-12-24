namespace Sniplake.Core.Models;

/// <summary>
/// The values of the status filter of the document list (and the dashboard and the search page) and what each lets through.
/// A value is empty (any status), the key of one status, or one of the two groups below.
/// </summary>
public static class StatusFilters
{
    /// <summary>Open documents: everything but the closed ones (<see cref="DocumentStatusField.IsClosed(DocumentStatus, bool)"/>).</summary>
    public const string NotClosed = "!out";

    /// <summary>The whole progress of the work: open documents and those that went out for good; only the obsolete ones are left out.</summary>
    public const string NotObsolete = "!obsolete";

    /// <summary>
    /// The filter the document list and the search page start with: the stored choice when it is a valid filter (empty is "any
    /// status"), otherwise, for settings saved before the choice existed (<paramref name="stored"/> is null), what the old
    /// yes/no setting said.
    /// </summary>
    public static string Resolve(string? stored, bool legacyAnyStatus)
    {
        if (stored is not null && (stored.Length == 0 || stored is NotClosed or NotObsolete || DocumentStatusField.TryParse(stored, out _)))
        {
            return stored.Length == 0 || stored is NotClosed or NotObsolete ? stored : stored.Trim().ToLowerInvariant();
        }

        return legacyAnyStatus ? string.Empty : NotObsolete;
    }

    /// <summary>Whether a document with this status passes <paramref name="filter"/>.</summary>
    public static bool Matches(string filter, DocumentStatus status, bool expectReturn) => filter switch
    {
        "" => true,
        NotClosed => !DocumentStatusField.IsClosed(status, expectReturn),
        NotObsolete => status != DocumentStatus.Obsolete,
        _ => DocumentStatusField.Key(status) == filter,
    };
}
