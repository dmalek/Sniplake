using Markdig.Syntax;

namespace Sniplake.Core.Markdown;

/// <summary>
/// Edits a Markdown text one piece at a time, the pieces being those of <see cref="MarkdownBlockSplitter"/> (a block of the top
/// level, or one item of a list), numbered in order from zero. Only the source of the piece changes; the rest of the text,
/// including unknown parts such as a header, stays byte for byte as it was. Every method returns null when the index is wrong.
/// </summary>
public static class MarkdownBlockEditor
{
    /// <summary>The Markdown of the piece.</summary>
    public static string? GetText(string markdown, int index) =>
        Find(markdown, index) is { } piece ? piece.Unit.Text : null;

    /// <summary>
    /// Where the piece <paramref name="index"/> of <paramref name="seen"/> is in <paramref name="current"/>, a later state of the same
    /// text (e.g. an AI tool wrote in the document while the piece was being edited). The piece is recognized by its text; null when it was
    /// changed or deleted, or when the same text occurs more than once, so it is not certain which one is meant.
    /// </summary>
    public static int? Locate(string seen, int index, string current)
    {
        var before = Units(seen);
        if (index < 0 || index >= before.Count)
        {
            return null;
        }

        if (string.Equals(seen, current, StringComparison.Ordinal))
        {
            return index;
        }

        var wanted = Comparable(before[index]);
        if (before.Count(unit => Comparable(unit) == wanted) > 1)
        {
            return null;
        }

        var found = Units(current).Select((unit, i) => (Text: Comparable(unit), Index: i)).Where(unit => unit.Text == wanted).ToList();
        return found.Count == 1 ? found[0].Index : null;
    }

    // Another program may have written the file with other line breaks; the piece is still the same.
    private static string Comparable(MarkdownUnit unit) => unit.Text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The text with the piece written as <paramref name="newText"/> (an empty text deletes it).</summary>
    public static string? Replace(string markdown, int index, string newText)
    {
        if (string.IsNullOrWhiteSpace(newText))
        {
            return Delete(markdown, index);
        }

        if (Find(markdown, index) is not { } piece)
        {
            return null;
        }

        var text = Normalize(newText, markdown).TrimEnd();
        return string.Concat(markdown.AsSpan(0, piece.Start), text, markdown.AsSpan(piece.End));
    }

    /// <summary>The text without the piece (and without the blank lines that only separated it).</summary>
    public static string? Delete(string markdown, int index)
    {
        if (Find(markdown, index) is not { } piece)
        {
            return null;
        }

        var left = markdown[..piece.Start];
        var right = markdown[piece.End..];
        var newline = NewLine(markdown);

        // The rest of the line the piece ended on, and its line break.
        right = SkipLineEnd(right);
        if (!piece.IsListItem)
        {
            right = TrimLeadingBlankLines(right);
        }

        if (right.Length == 0)
        {
            // It was the last piece: no blank lines are left dangling at the end.
            left = left.TrimEnd('\r', '\n', ' ', '\t');
            return left.Length == 0 ? string.Empty : left + newline;
        }

        if (!piece.IsListItem && left.Length > 0 && !left.EndsWith('\n'))
        {
            left += newline;
        }

        return left + right;
    }

    /// <summary>
    /// The text with a new piece written after the piece <paramref name="afterIndex"/> (-1: at the start). A list item
    /// (a text that starts with a list marker) put after an item becomes the next item of that list; anything else comes
    /// after the block, or after the whole list.
    /// </summary>
    public static string? Insert(string markdown, int afterIndex, string newText)
    {
        if (string.IsNullOrWhiteSpace(newText))
        {
            return null;
        }

        var newline = NewLine(markdown);
        var text = Normalize(newText, markdown).TrimEnd();

        if (afterIndex < 0)
        {
            var unitsAtStart = Units(markdown);
            if (unitsAtStart.Count == 0)
            {
                return text + newline;
            }

            // At the very start, before everything (a header or leading blank lines included) the text is not touched.
            var first = unitsAtStart[0].Block.Span.Start;
            return markdown[..first] + text + newline + newline + markdown[first..];
        }

        if (Find(markdown, afterIndex) is not { } piece)
        {
            return null;
        }

        if (piece.IsListItem && StartsWithListMarker(text))
        {
            // The next item goes on the line below, indented like the one it follows.
            var indent = LineIndent(markdown, piece.Start);
            var item = indent + text.TrimStart();
            return markdown[..piece.End] + newline + item + markdown[piece.End..];
        }

        var end = piece.End;
        if (piece.IsListItem && piece.Unit.Block.Parent is ListBlock list)
        {
            end = Math.Max(end, TrimmedEnd(markdown, list));
        }

        // A blank line before and after the new block; what followed stays where it was.
        var after = TrimLeadingBlankLines(SkipLineEnd(markdown[end..]));
        return markdown[..end] + newline + newline + text + newline + (after.Length == 0 ? string.Empty : newline + after);
    }

    /// <summary>The text with <paramref name="newText"/> (any amount of Markdown, e.g. a pasted document) written after the last piece; into an empty document it becomes the whole text.</summary>
    public static string? Append(string markdown, string newText) =>
        Insert(markdown, Units(markdown).Count - 1, newText);

    private sealed record Piece(MarkdownUnit Unit, int Start, int End, bool IsListItem);

    private static IReadOnlyList<MarkdownUnit> Units(string markdown) =>
        MarkdownBlockSplitter.Units(Markdig.Markdown.Parse(markdown, MarkdownBlockSplitter.Pipeline), markdown);

    private static Piece? Find(string markdown, int index)
    {
        if (index < 0)
        {
            return null;
        }

        var units = Units(markdown);
        if (index >= units.Count)
        {
            return null;
        }

        var unit = units[index];
        var start = unit.Block.Span.Start;
        return new Piece(unit, start, start + unit.Text.Length, unit.Block is ListItemBlock);
    }

    private static int TrimmedEnd(string markdown, Block block)
    {
        var text = markdown.Substring(block.Span.Start, block.Span.End - block.Span.Start + 1).TrimEnd();
        return block.Span.Start + text.Length;
    }

    private static string NewLine(string markdown) => markdown.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    // What the user typed in a box has the line breaks of the platform; the document keeps its own.
    private static string Normalize(string text, string markdown) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", NewLine(markdown), StringComparison.Ordinal);

    private static string SkipLineEnd(string text)
    {
        var i = 0;
        while (i < text.Length && text[i] is ' ' or '\t')
        {
            i++;
        }

        if (i < text.Length && text[i] == '\r')
        {
            i++;
        }

        if (i < text.Length && text[i] == '\n')
        {
            i++;
        }

        return text[i..];
    }

    // Removes whole blank lines from the start (the indentation of a non-blank line is kept).
    private static string TrimLeadingBlankLines(string text)
    {
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            var lineEnd = text.IndexOf('\n', i);
            var line = lineEnd < 0 ? text[i..] : text[i..lineEnd];
            if (line.Trim().Length > 0)
            {
                break;
            }

            if (lineEnd < 0)
            {
                return string.Empty;
            }

            i = lineEnd + 1;
            start = i;
        }

        return text[start..];
    }

    private static string LineIndent(string markdown, int position)
    {
        var lineStart = markdown.LastIndexOf('\n', Math.Max(position - 1, 0)) + 1;
        if (position == 0)
        {
            lineStart = 0;
        }

        return markdown[lineStart..position].All(c => c is ' ' or '\t') ? markdown[lineStart..position] : string.Empty;
    }

    private static bool StartsWithListMarker(string text)
    {
        var t = text.TrimStart();
        if (t.Length >= 2 && t[0] is '-' or '*' or '+' && t[1] == ' ')
        {
            return true;
        }

        var digits = 0;
        while (digits < t.Length && char.IsAsciiDigit(t[digits]))
        {
            digits++;
        }

        return digits is > 0 and <= 9 && digits + 1 < t.Length && t[digits] is '.' or ')' && t[digits + 1] == ' ';
    }
}
