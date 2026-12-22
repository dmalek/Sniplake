using System.Text.RegularExpressions;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>
/// Enter continues a Markdown list or block quote (also a list inside a quote), Enter on an empty item ends it,
/// Tab / Shift+Tab change the nesting of list items and quotes.
/// </summary>
public static partial class ListEditing
{
    /// <summary>
    /// The change for Enter with the caret (no selection) at <paramref name="caret"/>, or null when the caret is not
    /// in the content of a list item or quote, so the editor should do its normal Enter.
    /// </summary>
    public static TextEdit? OnEnter(string text, int caret)
    {
        var lineStart = MarkdownLines.LineStart(text, caret);
        var lineEnd = MarkdownLines.LineEnd(text, caret);
        var line = text[lineStart..lineEnd];

        var quote = Quote().Match(line);
        var rest = quote.Success ? line[quote.Length..] : line;
        var item = ListItem().Match(rest);
        if (!quote.Success && !item.Success)
        {
            return null;
        }

        var contentStart = lineStart + (quote.Success ? quote.Length : 0) + (item.Success ? item.Length : 0);
        if (caret < contentStart || MarkdownLines.IsInsideFence(text, lineStart))
        {
            return null;
        }

        var quotePrefix = quote.Success ? WithTrailingSpace(quote.Value) : string.Empty;
        if (text[contentStart..lineEnd].Trim().Length == 0)
        {
            // An empty list item loses its marker (a quote stays); an empty quote line loses one level.
            var replacement = item.Success ? quotePrefix : OneLevelLess(quote.Value);
            return new TextEdit(lineStart, lineEnd - lineStart, replacement, lineStart + replacement.Length);
        }

        var prefix = quotePrefix;
        if (item.Success)
        {
            var marker = item.Groups["marker"].Value;
            var next = char.IsDigit(marker[0]) ? (int.Parse(marker[..^1]) + 1) + marker[^1..] : marker;
            var task = item.Groups["task"].Success ? "[ ] " : string.Empty;
            prefix += item.Groups["indent"].Value + next + item.Groups["space"].Value + task;
        }

        var insert = MarkdownLines.NewLine(text) + prefix;
        return new TextEdit(caret, 0, insert, caret + insert.Length);
    }

    /// <summary>
    /// Indents or outdents the list items and quote lines among the lines touched by the selection; null when none of
    /// them is one (Tab then keeps its normal behaviour) or nothing would change. A quote line gets one more level
    /// ("&gt; &gt; "), a list item inside or outside a quote is moved by the width of its marker.
    /// </summary>
    public static TextEdit? Indent(string text, int selectionStart, int selectionLength, bool outdent)
    {
        var firstLine = MarkdownLines.LineStart(text, selectionStart);
        var selectionEnd = selectionStart + selectionLength;
        var lastPosition = selectionLength > 0 && text[selectionEnd - 1] == '\n' ? selectionEnd - 1 : selectionEnd;
        var lastLineEnd = MarkdownLines.LineEnd(text, lastPosition);

        var block = text[firstLine..lastLineEnd];
        var newLine = MarkdownLines.NewLine(text);
        var lines = block.Split(newLine);

        var changed = false;
        var delta = new int[lines.Length];
        var offset = firstLine;
        for (var i = 0; i < lines.Length; i++)
        {
            var original = lines[i];
            if (!MarkdownLines.IsInsideFence(text, offset))
            {
                lines[i] = outdent ? Outdent(original) : Indent(original);
                delta[i] = lines[i].Length - original.Length;
                changed |= delta[i] != 0;
            }
            offset += original.Length + newLine.Length;
        }

        if (!changed)
        {
            return null;
        }

        var newStart = Math.Max(firstLine, selectionStart + delta[0]);
        var newEnd = Math.Max(newStart, selectionEnd + delta.Sum());
        return new TextEdit(firstLine, block.Length, string.Join(newLine, lines), newStart, newEnd - newStart);
    }

    private static string Indent(string line)
    {
        var quote = Quote().Match(line);
        var head = quote.Success ? quote.Value : string.Empty;
        var item = ListItem().Match(line[head.Length..]);
        if (item.Success)
        {
            return head + new string(' ', item.Groups["marker"].Length + 1) + line[head.Length..];
        }
        return quote.Success ? quote.Groups["indent"].Value + "> " + line[quote.Groups["indent"].Length..] : line;
    }

    private static string Outdent(string line)
    {
        var quote = Quote().Match(line);
        var head = quote.Success ? quote.Value : string.Empty;
        var rest = line[head.Length..];
        var item = ListItem().Match(rest);
        if (item.Success)
        {
            var remove = Math.Min(item.Groups["marker"].Length + 1, rest.Length - rest.TrimStart(' ').Length);
            if (remove == 0 && rest.StartsWith('\t'))
            {
                remove = 1;
            }
            return head + rest[remove..];
        }

        // The last quote level stays: only a nested quote ("> > ") loses a level.
        return quote.Success && quote.Groups["levels"].Value.Count(c => c == '>') > 1
            ? quote.Groups["indent"].Value + line[(quote.Groups["indent"].Length + (quote.Groups["levels"].Value.StartsWith("> ") ? 2 : 1))..]
            : line;
    }

    private static string WithTrailingSpace(string quotePrefix) => quotePrefix.EndsWith('>') ? quotePrefix + " " : quotePrefix;

    private static string OneLevelLess(string quotePrefix)
    {
        var match = Quote().Match(quotePrefix);
        var levels = match.Groups["levels"].Value.Count(c => c == '>');
        return levels > 1 ? match.Groups["indent"].Value + string.Concat(Enumerable.Repeat("> ", levels - 1)) : string.Empty;
    }

    // indent, marker ("-", "*", "+", "1." or "1)"), the space after it, and an optional task box.
    [GeneratedRegex(@"^(?<indent>[ \t]*)(?<marker>[-*+]|\d{1,9}[.)])(?<space>[ \t]+)(?<task>\[[ xX]\][ \t]+)?")]
    private static partial Regex ListItem();

    // indent and one or more ">" levels, each with an optional space.
    [GeneratedRegex(@"^(?<indent>[ \t]{0,3})(?<levels>(?:>[ \t]?)+)")]
    private static partial Regex Quote();
}
