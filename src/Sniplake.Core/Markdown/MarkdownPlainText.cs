using System.Text.RegularExpressions;

namespace Sniplake.Core.Markdown;

/// <summary>Turns Markdown into plain text for one-line previews in lists ("### Title" becomes "Title").</summary>
public static partial class MarkdownPlainText
{
    /// <summary>
    /// The first line of <paramref name="markdown"/> that has readable text, without Markdown syntax, at most
    /// <paramref name="maxLength"/> characters. Code fences, rules and table separators are skipped.
    /// </summary>
    public static string FirstLine(string markdown, int maxLength = 120)
    {
        foreach (var raw in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = Clean(raw);
            if (line.Length > 0)
            {
                return line.Length > maxLength ? line[..maxLength] : line;
            }
        }

        return string.Empty;
    }

    /// <summary>One line without its Markdown syntax; empty when the line only holds syntax (fence, rule, table separator).</summary>
    public static string Clean(string line)
    {
        var text = line.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal) || text.StartsWith("~~~", StringComparison.Ordinal)
            || RuleOrSeparator().IsMatch(text))
        {
            return string.Empty;
        }

        text = LinePrefix().Replace(text, string.Empty);                  // "### ", "> ", "- ", "1. ", "- [ ] "
        text = Image().Replace(text, "$1");                               // ![alt](url)
        text = Link().Replace(text, "$1");                                // [text](url), [text][ref]
        text = FootnoteMark().Replace(text, string.Empty);                // [^1]
        text = InlineCode().Replace(text, "$1");                          // `code`
        text = Emphasis().Replace(text, "$2");                            // **bold**, *it*, ~~gone~~, ++ins++
        text = UnderscoreEmphasis().Replace(text, "$2");                  // __bold__, _it_ (not snake_case)
        text = text.Replace("|", " ").Replace("\\", string.Empty);        // table cells, escapes
        return Spaces().Replace(text, " ").Trim();
    }

    [GeneratedRegex(@"^(\|?\s*:?-{3,}:?\s*)+\|?$|^([-*_=])(\s*\2){2,}$")]
    private static partial Regex RuleOrSeparator();

    [GeneratedRegex(@"^(#{1,6}\s+|(>\s?)+|[-*+]\s+(\[[ xX]\]\s+)?|\d+[.)]\s+)+")]
    private static partial Regex LinePrefix();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Image();

    [GeneratedRegex(@"\[([^\]]*)\](\([^)]*\)|\[[^\]]*\])")]
    private static partial Regex Link();

    [GeneratedRegex(@"\[\^[^\]]*\]")]
    private static partial Regex FootnoteMark();

    [GeneratedRegex(@"`+([^`]*)`+")]
    private static partial Regex InlineCode();

    [GeneratedRegex(@"(\*{1,3}|~~|\+\+)(?=\S)(.+?)(?<=\S)\1")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"(?<!\w)(_{1,3})(?=\S)(.+?)(?<=\S)\1(?!\w)")]
    private static partial Regex UnderscoreEmphasis();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
