namespace Sniplake.Core.Search;

/// <summary>
/// Search with explicit criteria: which parts to look into, all/any term, whole words, scope, tags, folder,
/// date range and sort order. Free text accepts the same filters as <see cref="SearchService"/>.
/// </summary>
public sealed class AdvancedSearchService
{
    private const int SnippetLength = 140;
    private const int SnippetLeadIn = 40;

    private readonly DocumentIndex _documentIndex;

    public AdvancedSearchService(DocumentIndex documentIndex)
    {
        _documentIndex = documentIndex;
    }

    /// <summary>Every tag in use (as written in the first document that has it), sorted.</summary>
    public IReadOnlyList<string> GetTags() =>
        _documentIndex.Documents
            .SelectMany(n => n.Document.Tags)
            .Where(t => t.Length > 0)
            .GroupBy(SearchTextNormalizer.Normalize)
            .Select(g => g.First())
            .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Every topic of the project documents as typed (distinct without regard to letter case, the first spelling wins), sorted.</summary>
    /// <summary>Every folder that holds documents, with its parent folders, sorted ("A", "A/B", ...).</summary>
    public IReadOnlyList<string> GetFolders()
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var indexed in _documentIndex.Documents)
        {
            var path = indexed.Document.FolderPath;
            while (path.Length > 0)
            {
                folders.Add(path);
                var slash = path.LastIndexOf('/');
                path = slash < 0 ? string.Empty : path[..slash];
            }
        }
        return folders.OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public IReadOnlyList<AdvancedSearchResult> Search(AdvancedSearchCriteria criteria)
    {
        var query = SearchQuery.Parse(criteria.Text);
        var tags = criteria.Tags.Select(SearchTextNormalizer.Normalize).Where(t => t.Length > 0).ToList();
        var folder = criteria.Folder is { Length: > 0 } f ? SearchTextNormalizer.Normalize(f) : null;

        var hits = SearchDocuments(criteria, query, tags, folder).ToList();

        return Sort(hits, criteria).Select(h => h.Result).ToList();
    }

    // ---- Documents -------------------------------------------------------------------------------------------------

    private IEnumerable<Hit> SearchDocuments(AdvancedSearchCriteria criteria, SearchQuery query, List<string> tags, string? folder)
    {
        foreach (var indexed in _documentIndex.Documents)
        {
            var date = criteria.DateKind == SearchDateKind.Created ? indexed.Document.Created : indexed.Document.Updated;
            if (!SearchService.PassesFilters(indexed, query.Filters)
                || !PassesStatus(indexed, criteria, query.Filters)
                || !PassesTags(indexed, tags, criteria.RequireAllTags)
                || !PassesFolder(indexed, folder, criteria.IncludeSubfolders)
                || !PassesDate(criteria, date))
            {
                continue;
            }

            var evaluation = Evaluate(query.Terms, criteria, term => Locate(indexed, term, criteria));
            if (evaluation is null)
            {
                continue;
            }

            yield return new Hit(
                new AdvancedSearchResult(
                    new SearchResult(evaluation.Rank, indexed.Document),
                    evaluation.MatchedIn,
                    Snippet(indexed.Document.Content, indexed.Content, query.Terms)),
                evaluation.TermsFound,
                indexed.Document.Title,
                indexed.Document.FolderPath,
                indexed.Document.Created,
                indexed.Document.Updated);
        }
    }

    private static bool PassesStatus(IndexedDocument document, AdvancedSearchCriteria criteria, IReadOnlyList<SearchFilter> filters)
    {
        if (criteria.Statuses.Count > 0)
        {
            return criteria.Statuses.Contains(document.Status);
        }
        return criteria.IncludeClosed || !SearchService.HiddenAsClosed(document, filters);
    }

    private static bool PassesTags(IndexedDocument document, List<string> tags, bool requireAll)
    {
        if (tags.Count == 0)
        {
            return true;
        }
        return requireAll
            ? tags.All(tag => document.Tags.Contains(tag))
            : tags.Any(tag => document.Tags.Contains(tag));
    }

    private static bool PassesFolder(IndexedDocument document, string? folder, bool includeSubfolders)
    {
        if (folder is null)
        {
            return true;
        }
        return document.Folder == folder
            || (includeSubfolders && document.Folder.StartsWith(folder + "/", StringComparison.Ordinal));
    }

    private static bool PassesDate(AdvancedSearchCriteria criteria, DateTime? date)
    {
        if (!criteria.HasDateRange)
        {
            return true;
        }
        if (date is null)
        {
            return false;
        }
        return (criteria.From is not { } from || date.Value.Date >= from.Date)
            && (criteria.To is not { } to || date.Value.Date <= to.Date);
    }

    /// <summary>Parts of the document in which the term was found, restricted to what the criteria ask for.</summary>
    private static SearchIn Locate(IndexedDocument document, string term, AdvancedSearchCriteria criteria)
    {
        var whole = criteria.WholeWords;
        var found = (SearchIn)0;

        if (criteria.In.HasFlag(SearchIn.Title) && Contains(document.Title, term, whole))
        {
            found |= SearchIn.Title;
        }
        if (criteria.In.HasFlag(SearchIn.Tags) && document.Tags.Any(tag => Contains(tag, term, whole)))
        {
            found |= SearchIn.Tags;
        }
        if (criteria.In.HasFlag(SearchIn.Folder) && Contains(document.Folder, term, whole))
        {
            found |= SearchIn.Folder;
        }
        if (criteria.In.HasFlag(SearchIn.Content) && Contains(document.Content, term, whole))
        {
            found |= SearchIn.Content;
        }
        return found;
    }

    // ---- Terms, ranking, snippets ------------------------------------------------------------------------------

    private sealed record Evaluation(SearchMatch Rank, SearchIn MatchedIn, int TermsFound);

    private sealed record Hit(
        AdvancedSearchResult Result, int TermsFound, string Title, string Folder, DateTime? Created, DateTime? Updated);

    /// <summary>Null when the terms do not match; otherwise the rank and where they were found.</summary>
    private static Evaluation? Evaluate(
        IReadOnlyList<string> terms, AdvancedSearchCriteria criteria, Func<string, SearchIn> locate)
    {
        if (terms.Count == 0)
        {
            return new Evaluation(SearchMatch.NoTerms, 0, 0);
        }

        var all = criteria.TermMode == SearchTermMode.All;
        var matched = (SearchIn)0;
        var found = 0;
        var worst = SearchMatch.Title;
        var best = SearchMatch.NoTerms;

        foreach (var term in terms)
        {
            var where = locate(term);
            if (where == 0)
            {
                if (all)
                {
                    return null;
                }
                continue;
            }

            found++;
            matched |= where;
            var rank = RankOf(where);
            worst = rank > worst ? rank : worst;
            best = rank < best ? rank : best;
        }

        return found == 0 ? null : new Evaluation(all ? worst : best, matched, found);
    }

    /// <summary>The strongest place a term was found, same order as <see cref="SearchService"/>.</summary>
    private static SearchMatch RankOf(SearchIn where) =>
        where.HasFlag(SearchIn.Title) ? SearchMatch.Title
        : where.HasFlag(SearchIn.Tags) ? SearchMatch.Tags
        : where.HasFlag(SearchIn.Folder) ? SearchMatch.Folder
        : SearchMatch.Content;

    private static bool Contains(string text, string term, bool wholeWord)
    {
        var index = text.IndexOf(term, StringComparison.Ordinal);
        if (!wholeWord)
        {
            return index >= 0;
        }

        while (index >= 0)
        {
            var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var end = index + term.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after)
            {
                return true;
            }
            index = text.IndexOf(term, index + 1, StringComparison.Ordinal);
        }
        return false;
    }

    /// <summary>One line around the first term found in the text; the start of the text when there is none.</summary>
    private static string Snippet(string original, string normalized, IReadOnlyList<string> terms)
    {
        var start = 0;
        if (normalized.Length == original.Length)
        {
            var hit = terms
                .Select(t => normalized.IndexOf(t, StringComparison.Ordinal))
                .Where(i => i >= 0)
                .DefaultIfEmpty(-1)
                .Min();
            start = Math.Max(0, hit - SnippetLeadIn);
        }

        var length = Math.Min(SnippetLength, original.Length - start);
        var text = original.Substring(start, length).ReplaceLineEndings(" ").Trim();
        return (start > 0 ? "…" : string.Empty) + text + (start + length < original.Length ? "…" : string.Empty);
    }

    private static IEnumerable<Hit> Sort(List<Hit> hits, AdvancedSearchCriteria criteria)
    {
        var text = NaturalStringComparer.Instance;
        var desc = criteria.Descending;

        IOrderedEnumerable<Hit> ByText(Func<Hit, string> key) =>
            desc ? hits.OrderByDescending(key, text) : hits.OrderBy(key, text);

        // Items without a date go last in either direction.
        IOrderedEnumerable<Hit> ByDate(Func<Hit, DateTime?> date) =>
            (desc
                ? hits.OrderByDescending(h => date(h) is not null).ThenByDescending(h => date(h))
                : hits.OrderBy(h => date(h) is null).ThenBy(h => date(h)))
            .ThenBy(h => h.Title, text);

        return criteria.Sort switch
        {
            AdvancedSortOrder.Title => ByText(h => h.Title),
            AdvancedSortOrder.Folder => ByText(h => h.Folder).ThenBy(h => h.Title, text),
            AdvancedSortOrder.Updated => ByDate(h => h.Updated),
            AdvancedSortOrder.Created => ByDate(h => h.Created),
            _ => hits
                .OrderBy(h => h.Result.Result.Match)
                .ThenByDescending(h => h.TermsFound)
                .ThenBy(h => h.Result.Result.Document is null ? 1 : 0)
                .ThenBy(h => h.Title, text),
        };
    }
}
