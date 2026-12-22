namespace Sniplake.Core.Search;

/// <summary>Parts of a document a search can look into.</summary>
[Flags]
public enum SearchIn
{
    Title = 1,
    Content = 2,
    Tags = 4,

    Folder = 16,
    All = Title | Content | Tags | Folder,
}

public enum SearchTermMode
{
    /// <summary>Every term must be found.</summary>
    All,

    /// <summary>At least one term must be found.</summary>
    Any,
}

public enum SearchDateKind
{
    Updated,
    Created,
}

public enum AdvancedSortOrder
{
    Relevance,
    Title,
    Updated,
    Created,
    Folder,
}

/// <summary>Everything the search page can ask for. An empty criteria matches everything in scope.</summary>
public sealed class AdvancedSearchCriteria
{
    /// <summary>Free text: plain terms and filters such as <c>tag:sql</c>, <c>mapa:SQL</c> or <c>projekt:alpha</c>.</summary>
    public string Text { get; init; } = string.Empty;

    public SearchIn In { get; init; } = SearchIn.All;

    public SearchTermMode TermMode { get; init; } = SearchTermMode.All;

    /// <summary>A term only matches whole words ("sql" does not match "mysql").</summary>
    public bool WholeWords { get; init; }

    /// <summary>Tags the document must have (exact, ignoring case and diacritics).</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>With several tags: the document needs all of them (true) or at least one (false).</summary>
    public bool RequireAllTags { get; init; } = true;

    /// <summary>Only documents in this folder (path relative to the root folder), or null for any folder.</summary>
    public string? Folder { get; init; }

    public bool IncludeSubfolders { get; init; } = true;

    public SearchDateKind DateKind { get; init; } = SearchDateKind.Updated;

    /// <summary>First day (inclusive) of the date range, or null for no lower limit.</summary>
    public DateTime? From { get; init; }

    /// <summary>Last day (inclusive) of the date range, or null for no upper limit.</summary>
    public DateTime? To { get; init; }

    /// <summary>
    /// Only project documents with one of these statuses (other documents have none, so they are left out); empty for any.
    /// Naming <see cref="DocumentStatus.Out"/> here (or with <c>status:</c> in the text) is how out documents are found.
    /// </summary>
    public IReadOnlyList<Models.DocumentStatus> Statuses { get; init; } = [];

    /// <summary>
    /// With no <see cref="Statuses"/>: also list closed documents (obsolete, or out and not coming back) .
    /// Off by default, so callers such as the MCP server keep hiding closed documents.
    /// </summary>
    public bool IncludeClosed { get; init; }

    public AdvancedSortOrder Sort { get; init; } = AdvancedSortOrder.Relevance;

    /// <summary>Reverse the order; for <see cref="AdvancedSortOrder.Relevance"/> it has no effect.</summary>
    public bool Descending { get; init; }

    public bool HasDateRange => From is not null || To is not null;
}
