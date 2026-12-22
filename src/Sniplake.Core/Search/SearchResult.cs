using Sniplake.Core.Models;

namespace Sniplake.Core.Search;

/// <summary>Where the search terms were found; the lower the value, the higher the result is ranked.</summary>
public enum SearchMatch
{
    Title = 0,
    Tags = 1,
    Folder = 2,
    Content = 3,

    /// <summary>The query has no plain terms (empty, or only filters), so there is nothing to rank by.</summary>
    NoTerms = 4,
}

/// <summary>A search hit: a document and where the terms were found in it.</summary>
public sealed record SearchResult(SearchMatch Match, Document? Document = null);
