using System.Text;
using System.Text.RegularExpressions;

namespace Sniplake.Core.Search;

public enum SearchFilterKind
{
    Tag,
    Folder,
    Title,

    /// <summary>The status of a project document (<c>status:editing</c>); matches the English name or the name in the interface language.</summary>
    Status,
}

/// <param name="Value">Normalized text the document must contain in the part the filter names.</param>
public sealed record SearchFilter(SearchFilterKind Kind, string Value);

/// <summary>
/// A parsed search query: plain terms (all must match) and targeted filters such as
/// <c>tag:sql</c>, <c>mapa:SQL/MSSQL</c> or <c>projekt:alpha</c>. Values may be quoted: <c>"two words"</c>.
/// </summary>
public sealed class SearchQuery
{
    private static readonly Regex FieldNamePattern = new(@"^[\p{L}\p{N}_-]+$", RegexOptions.Compiled);

    /// <summary>Normalized plain-text terms.</summary>
    public IReadOnlyList<string> Terms { get; init; } = [];

    public IReadOnlyList<SearchFilter> Filters { get; init; } = [];

    public bool IsEmpty => Terms.Count == 0 && Filters.Count == 0;

    public static SearchQuery Parse(string? query)
    {
        var terms = new List<string>();
        var filters = new List<SearchFilter>();

        foreach (var token in Tokenize(query ?? string.Empty))
        {
            var colon = token.IndexOf(':');
            if (colon > 0 && FieldNamePattern.IsMatch(token[..colon]) && TryCreateFilter(token, colon, out var filter))
            {
                if (filter is not null)
                {
                    filters.Add(filter);
                }
                continue; // a filter, or a filter still being typed ("tag:"), is never a plain term
            }

            var normalized = SearchTextNormalizer.Normalize(token);
            if (normalized.Length > 0)
            {
                terms.Add(normalized);
            }
        }

        return new SearchQuery { Terms = terms, Filters = filters };
    }

    /// <summary>Returns false if the token should be treated as plain text; filter is null for an empty value.</summary>
    private static bool TryCreateFilter(
        string token, int colon, out SearchFilter? filter)
    {
        filter = null;
        var name = SearchTextNormalizer.Normalize(token[..colon]);
        var kind = name switch
        {
            "tag" or "tagovi" => SearchFilterKind.Tag,
            "mapa" or "folder" => SearchFilterKind.Folder,
            "naslov" or "title" => SearchFilterKind.Title,
            "status" => SearchFilterKind.Status,
            _ => (SearchFilterKind?)null,
        };
        if (kind is null)
        {
            return false;
        }

        var value = SearchTextNormalizer.Normalize(token[(colon + 1)..]);
        if (value.Length > 0)
        {
            filter = new SearchFilter(kind.Value, value);
        }
        return true;
    }

    /// <summary>Splits on whitespace; double quotes group words and are removed.</summary>
    private static IEnumerable<string> Tokenize(string query)
    {
        var current = new StringBuilder();
        var inQuotes = false;

        foreach (var ch in query)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (char.IsWhiteSpace(ch) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }
            }
            else
            {
                current.Append(ch);
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }
}
