using System.Text.RegularExpressions;

namespace Sniplake.Core.Markdown;

/// <summary>What kind of box suits the text of a block when it is edited on its own.</summary>
public enum BlockEditShape
{
    /// <summary>Free text of several lines (a paragraph, a quote, a code block).</summary>
    Text,

    /// <summary>One line only (a heading, a rule); Enter accepts.</summary>
    SingleLine,

    /// <summary>One item of a list (bullet, numbered, task); Enter starts the next item.</summary>
    ListItem,

    /// <summary>A table: wide, and as tall as its rows.</summary>
    Table,
}

/// <summary>Chooses the <see cref="BlockEditShape"/> of a block's text and continues a list when Enter is pressed in an item.</summary>
public static partial class BlockEditShapes
{
    [GeneratedRegex(@"^\s{0,3}#{1,6}(\s|$)")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?:(?<bullet>[-*+])|(?<number>\d{1,9})(?<delimiter>[.)]))[ \t]+(?:\[(?<check>[ xX])\][ \t]+)?(?<rest>.*)$")]
    private static partial Regex ListLinePattern();

    [GeneratedRegex(@"^\s{0,3}(?:(?:-\s*){3,}|(?:\*\s*){3,}|(?:_\s*){3,})$")]
    private static partial Regex RulePattern();

    public static BlockEditShape Of(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
        var first = lines[0];

        if (lines.Length == 1 && (HeadingPattern().IsMatch(first) || RulePattern().IsMatch(first)))
        {
            return BlockEditShape.SingleLine;
        }

        if (first.TrimStart().StartsWith('|') && lines.All(l => l.TrimStart().StartsWith('|') || l.Trim().Length == 0))
        {
            return BlockEditShape.Table;
        }

        if (ListLinePattern().IsMatch(first) && !RulePattern().IsMatch(first))
        {
            return BlockEditShape.ListItem;
        }

        return BlockEditShape.Text;
    }

    /// <summary>
    /// The start of the next list item after <paramref name="line"/> ("- [ ] ", "2. "...), or null when the line is not a list
    /// item. An item with no text yet gives an empty string: Enter on it ends the list instead of adding another empty item.
    /// </summary>
    public static string? NextItemPrefix(string line)
    {
        var match = ListLinePattern().Match(line);
        if (!match.Success)
        {
            return null;
        }

        if (match.Groups["rest"].Value.Trim().Length == 0)
        {
            return string.Empty;
        }

        var indent = match.Groups["indent"].Value;
        var marker = match.Groups["bullet"].Success
            ? match.Groups["bullet"].Value
            : (int.Parse(match.Groups["number"].Value) + 1) + match.Groups["delimiter"].Value;
        return indent + marker + " " + (match.Groups["check"].Success ? "[ ] " : string.Empty);
    }

    /// <summary>
    /// An empty row for the table row <paramref name="line"/> (the same number of cells, "|  |  |"), or null when the line is
    /// not a table row. <see cref="TableRowCaret"/> is where typing starts in it.
    /// </summary>
    public static string? NextTableRow(string line)
    {
        var t = line.Trim();
        if (!t.StartsWith('|'))
        {
            return null;
        }

        var pipes = 0;
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] == '\\')
            {
                i++;
            }
            else if (t[i] == '|')
            {
                pipes++;
            }
        }

        var cells = Math.Max(t.Length > 1 && t.EndsWith('|') && t[^2] != '\\' ? pipes - 1 : pipes, 1);
        return "|" + string.Concat(Enumerable.Repeat("  |", cells));
    }

    /// <summary>The position in a row made by <see cref="NextTableRow"/> where its first cell's text goes.</summary>
    public const int TableRowCaret = 2;
}
