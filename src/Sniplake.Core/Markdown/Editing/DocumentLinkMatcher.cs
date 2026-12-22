using System.Text.RegularExpressions;
using Sniplake.Core.Models;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>Finds the relative links between documents in a text.</summary>
public static partial class DocumentLinkMatcher
{
    // A Markdown link or image target: [text](target) or [text](target "title"); only the target is looked at.
    [GeneratedRegex(@"(?<=\]\()(?<href>[^)\s]+)(?=[)\s])")]
    private static partial Regex LinkTarget();

    /// <summary>Whether the text has a relative link that points at the document with this path.</summary>
    public static bool LinksTo(string text, string fromPath, string targetPath)
    {
        foreach (Match match in LinkTarget().Matches(text))
        {
            var target = DocumentLinkResolver.Resolve(fromPath, match.Value);
            if (target is not null
                && string.Equals(target.Path, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
