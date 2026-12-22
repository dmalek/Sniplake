using Sniplake.Core.Search;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>Languages offered after a code fence and in the slash menu; the most used come first.</summary>
public static class CodeLanguages
{
    public static IReadOnlyList<string> All { get; } =
    [
        "sql", "csharp", "json", "xml", "powershell", "bash", "yaml", "javascript", "typescript", "html", "css",
        "python", "java", "go", "rust", "markdown", "mermaid", "diff", "ini", "text",
    ];

    /// <summary>Languages starting with <paramref name="query"/> first, then those containing it; all of them for an empty query.</summary>
    public static IReadOnlyList<string> Filter(string query)
    {
        var q = SearchTextNormalizer.Normalize(query);
        if (q.Length == 0)
        {
            return All;
        }

        return [.. All.Where(l => l.StartsWith(q, StringComparison.Ordinal)),
                .. All.Where(l => !l.StartsWith(q, StringComparison.Ordinal) && l.Contains(q, StringComparison.Ordinal))];
    }
}
