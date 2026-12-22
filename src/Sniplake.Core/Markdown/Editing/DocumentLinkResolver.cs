using Sniplake.Core.Models;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>The document a Markdown link points to; <paramref name="Path"/> is relative to the root folder of the documents, "/" separators.</summary>
public sealed record ResolvedDocumentLink(string Path);

/// <summary>
/// Turns the href of a relative link in a document into the document it points to. A link that leaves the root folder is not a link to a document.
/// </summary>
public static class DocumentLinkResolver
{
    /// <param name="fromPath">Relative path of the open document, or null when none is saved.</param>
    /// <param name="href">The link target as written in the Markdown.</param>
    /// <returns>The target document, or null when the href is not a link to a document file.</returns>
    public static ResolvedDocumentLink? Resolve(string? fromPath, string href) =>
        Candidates(fromPath, href).FirstOrDefault();

    /// <summary>
    /// Every document a link may mean, most likely first: relative to the folder of the open document, then (for documents written
    /// against a project or documents root, e.g. <c>Plans/x.md</c>) relative to the project folder and to the root.
    /// </summary>
    public static IReadOnlyList<ResolvedDocumentLink> Candidates(string? fromPath, string href)
    {
        var folders = fromPath is null
            ? []
            : fromPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).SkipLast(1).ToList();

        var result = new List<ResolvedDocumentLink>();
        var bases = new List<List<string>> { folders };
        if (folders.Count > 1)
        {
            bases.Add(folders.Take(1).ToList()); // the project folder
        }

        if (folders.Count > 0)
        {
            bases.Add([]);
        }

        foreach (var folderBase in bases)
        {
            if (ResolveFrom(folderBase, href) is { } link && !result.Contains(link))
            {
                result.Add(link);
            }
        }

        return result;
    }

    private static ResolvedDocumentLink? ResolveFrom(List<string> folders, string href)
    {
        var target = href.Trim();
        var cut = target.IndexOfAny(['#', '?']);
        if (cut >= 0)
        {
            target = target[..cut];
        }

        if (target.Length == 0 || target.Contains("://", StringComparison.Ordinal) || target.Contains(':')
            || target.StartsWith('/') || target.StartsWith('\\'))
        {
            return null; // in-page anchor, web address, mailto:, drive letter or absolute path
        }

        try
        {
            target = Uri.UnescapeDataString(target);
        }
        catch (UriFormatException)
        {
            return null;
        }

        target = target.Replace('\\', '/');
        // Documents are ".md" files (the link completion writes the real file name).
        if (!target.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var stack = new List<string>(folders);

        foreach (var part in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (stack.Count == 0)
                {
                    return null; // leaves the root folder
                }

                stack.RemoveAt(stack.Count - 1);
                continue;
            }

            stack.Add(part);
        }

        return stack.Count == 0 ? null : new ResolvedDocumentLink(string.Join('/', stack));
    }
}
