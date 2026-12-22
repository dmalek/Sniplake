namespace Sniplake.Core.Search;

/// <summary>
/// Searches documents. All terms of a query must match. Results are ranked by where the terms
/// were found: title first, then tags, then the folder path, then content.
/// </summary>
public sealed class SearchService
{
    private readonly DocumentIndex _documentIndex;

    public SearchService(DocumentIndex documentIndex)
    {
        _documentIndex = documentIndex;
    }

    /// <summary>An empty query returns everything.</summary>
    public IReadOnlyList<SearchResult> Search(string? text)
    {
        var query = SearchQuery.Parse(text);

        // OrderBy is stable, so documents keep their title order within a rank.
        return SearchDocuments(query).OrderBy(r => r.Match).ToList();
    }

    private IEnumerable<SearchResult> SearchDocuments(SearchQuery query)
    {
        var matches = new List<SearchResult>();
        foreach (var indexed in _documentIndex.Documents)
        {
            if (!PassesFilters(indexed, query.Filters) || HiddenAsClosed(indexed, query.Filters))
            {
                continue;
            }

            var match = RankTerms(indexed, query.Terms);
            if (match is not null)
            {
                matches.Add(new SearchResult(match.Value, indexed.Document));
            }
        }

        return matches.OrderBy(m => m.Document!.Title, NaturalStringComparer.Instance);
    }

    internal static bool PassesFilters(IndexedDocument document, IReadOnlyList<SearchFilter> filters) =>
        filters.All(filter => filter.Kind switch
        {
            SearchFilterKind.Tag => document.Tags.Any(tag => tag.Contains(filter.Value, StringComparison.Ordinal)),
            SearchFilterKind.Folder => document.Folder.Contains(filter.Value, StringComparison.Ordinal),
            SearchFilterKind.Title => document.Title.Contains(filter.Value, StringComparison.Ordinal),
            SearchFilterKind.Status => StatusMatches(document.Status, filter.Value),
            _ => false,
        });

    /// <summary>The value (normalized) is the start of the status name, in English or in the language of the interface.</summary>
    private static bool StatusMatches(Models.DocumentStatus status, string value) =>
        Models.DocumentStatusField.Key(status).StartsWith(value, StringComparison.Ordinal)
        || SearchTextNormalizer.Normalize(Models.DocumentStatusField.Label(status)).StartsWith(value, StringComparison.Ordinal);

    /// <summary>
    /// A closed document (obsolete, or out and not expected back) is not found unless the search asks for statuses: its copy
    /// may no longer be right, or it is outdated. Asking is a <c>status:</c> filter in the text.
    /// </summary>
    internal static bool HiddenAsClosed(IndexedDocument document, IReadOnlyList<SearchFilter> filters) =>
        document.IsClosed
        && !filters.Any(f => f.Kind == SearchFilterKind.Status);

    /// <summary>The rank of the document for the terms (the weakest place any term was found), or null if a term is missing.</summary>
    private static SearchMatch? RankTerms(IndexedDocument document, IReadOnlyList<string> terms)
    {
        if (terms.Count == 0)
        {
            return SearchMatch.NoTerms;
        }

        var worst = SearchMatch.Title;
        foreach (var term in terms)
        {
            var match = RankTerm(document, term);
            if (match is null)
            {
                return null;
            }
            if (match > worst)
            {
                worst = match.Value;
            }
        }
        return worst;
    }

    private static SearchMatch? RankTerm(IndexedDocument document, string term)
    {
        if (document.Title.Contains(term, StringComparison.Ordinal))
        {
            return SearchMatch.Title;
        }
        if (document.Tags.Any(tag => tag.Contains(term, StringComparison.Ordinal)))
        {
            return SearchMatch.Tags;
        }
        if (document.Folder.Contains(term, StringComparison.Ordinal))
        {
            return SearchMatch.Folder;
        }
        return document.Content.Contains(term, StringComparison.Ordinal) ? SearchMatch.Content : null;
    }
}
