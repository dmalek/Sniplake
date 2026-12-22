namespace Sniplake.Core.Search;

/// <summary>A hit of the advanced search: the document, where the terms were found and a text excerpt.</summary>
/// <param name="MatchedIn">Parts of the document in which at least one term was found (none when the query has no terms).</param>
/// <param name="Snippet">One line of text around the first match in the content, or the start of the content.</param>
public sealed record AdvancedSearchResult(SearchResult Result, SearchIn MatchedIn, string Snippet);
