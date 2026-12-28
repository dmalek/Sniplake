using System.Text.RegularExpressions;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>The inline formats the block menu can put on a selection.</summary>
public enum InlineFormat
{
    Bold,
    Italic,
    Strikethrough,
}

/// <summary>
/// Bold, italic and strikethrough (and taking them off again) for text that was selected in the <em>preview</em>: the page only says
/// which words were selected, so they are looked up in the Markdown of their block. The format is only applied when that text is found
/// exactly once; otherwise it is not certain which part was meant and nothing changes (null).
/// </summary>
public static class MarkdownInlineFormatting
{
    private static readonly string[] ClearOrder = ["~~", "**", "__", "*", "_"];

    /// <summary>True when <paramref name="selection"/> occurs exactly once in <paramref name="block"/>, so a format can be put on it.</summary>
    public static bool CanFormat(string block, string selection) => Find(block, selection) is not null;

    /// <summary>
    /// The block with <paramref name="format"/> put on the selected text, or taken off if the text already has it (the markers are removed
    /// like Ctrl+B does in the editor). Null when the selection is not found exactly once.
    /// </summary>
    public static string? Toggle(string block, string selection, InlineFormat format)
    {
        if (Find(block, selection) is not { } found)
        {
            return null;
        }

        var marker = format switch
        {
            InlineFormat.Bold => "**",
            InlineFormat.Italic => "*",
            _ => "~~",
        };
        return SelectionWrapping.Toggle(block, found.Start, found.Length, marker).ApplyTo(block);
    }

    /// <summary>The block with bold, italic and strikethrough taken off the selected text; null when the selection is not found exactly once.</summary>
    public static string? Clear(string block, string selection)
    {
        if (Find(block, selection) is not { } found)
        {
            return null;
        }

        var (start, length) = found;
        var text = block;
        for (var round = 0; round < ClearOrder.Length; round++)
        {
            var changed = false;
            foreach (var marker in ClearOrder)
            {
                var m = marker.Length;
                if (start >= m && start + length + m <= text.Length
                    && text.AsSpan(start - m, m).SequenceEqual(marker) && text.AsSpan(start + length, m).SequenceEqual(marker)
                    && !(m == 1 && IsPartOfLongerRun(text, start, length, marker[0])))
                {
                    // the markers just outside the selection
                    text = text.Remove(start + length, m).Remove(start - m, m);
                    start -= m;
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        return text;
    }

    // "*" next to another "*" belongs to a bold marker, not to an italic one.
    private static bool IsPartOfLongerRun(string text, int start, int length, char c) =>
        (start - 2 >= 0 && text[start - 2] == c) || (start + length + 1 < text.Length && text[start + length + 1] == c);

    /// <summary>Where the selection is in the block: the text as it is, or else with any white space (a line break in a paragraph shows as a space).</summary>
    private static (int Start, int Length)? Find(string block, string selection)
    {
        var wanted = selection.Trim();
        if (wanted.Length == 0)
        {
            return null;
        }

        var exact = block.IndexOf(wanted, StringComparison.Ordinal);
        if (exact >= 0)
        {
            return block.IndexOf(wanted, exact + 1, StringComparison.Ordinal) < 0 ? (exact, wanted.Length) : null;
        }

        var pattern = string.Join(@"\s+", wanted.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
        var matches = Regex.Matches(block, pattern);
        return matches.Count == 1 ? (matches[0].Index, matches[0].Length) : null;
    }
}
