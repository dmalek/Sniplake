using Sniplake.Core.Models;
using Sniplake.Core.Search;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>A document that can be linked to; <paramref name="Path"/> is its relative path with "/" separators.</summary>
public sealed record LinkTarget(string Title, string Path);

public static class DocumentLinks
{
    /// <summary>Targets whose title or path contains <paramref name="query"/> (diacritics and case ignored); title prefix matches first.</summary>
    public static IReadOnlyList<LinkTarget> Filter(IEnumerable<LinkTarget> targets, string query, int max = 50)
    {
        var q = SearchTextNormalizer.Normalize(query.Trim());
        var list = targets.Select(t => (Target: t, Title: SearchTextNormalizer.Normalize(t.Title), Path: SearchTextNormalizer.Normalize(t.Path)));
        if (q.Length == 0)
        {
            return [.. list.OrderBy(x => x.Title, StringComparer.Ordinal).Select(x => x.Target).Take(max)];
        }

        return
        [
            .. list.Where(x => x.Title.Contains(q, StringComparison.Ordinal) || x.Path.Contains(q, StringComparison.Ordinal))
                .OrderBy(x => x.Title.StartsWith(q, StringComparison.Ordinal) ? 0 : x.Title.Contains(q, StringComparison.Ordinal) ? 1 : 2)
                .ThenBy(x => x.Title, StringComparer.Ordinal)
                .Select(x => x.Target)
                .Take(max),
        ];
    }


    /// <summary>
    /// The path of <paramref name="target"/> relative to the folder of <paramref name="from"/> (the open document), made safe for a
    /// Markdown link.
    /// </summary>
    public static string RelativePath(string? from, string target)
    {
        var to = target.Replace('\\', '/').Split('/');
        var fromDirs = from is null ? [] : from.Replace('\\', '/').Split('/')[..^1];
        var common = 0;
        while (common < fromDirs.Length && common < to.Length - 1
               && string.Equals(fromDirs[common], to[common], StringComparison.OrdinalIgnoreCase))
        {
            common++;
        }

        var parts = Enumerable.Repeat("..", fromDirs.Length - common).Concat(to[common..]);
        return Escape(string.Join('/', parts));
    }

    private static string Escape(string path) => path
        .Replace("%", "%25").Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29")
        .Replace("<", "%3C").Replace(">", "%3E");
}
