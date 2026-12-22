using Sniplake.Core.Models;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>Builds the text change for an accepted completion. The replaced range always ends at the caret (plus a closing "]]" or ")" when present).</summary>
public static class CompletionApplier
{
    public static TextEdit Slash(string text, CompletionContext context, int caret, SlashItem item)
    {
        if (item.Id == SlashMenu.FootnoteId)
        {
            return WithDefinition(text, context, caret, "[^{0}]", @"^\[\^(\d+)\]:", "[^{0}]: ", caretInDefinition: true);
        }
        if (item.Id == SlashMenu.ReferenceLinkId)
        {
            return WithDefinition(text, context, caret, "[" + SlashMenu.CaretMarker + "][{0}]", @"^\[(\d+)\]:", "[{0}]: ", caretInDefinition: false);
        }

        var (insert, caretInInsert) = SlashMenu.ResolveCaret(item.Insert);
        return Replace(text, context.Start, caret - context.Start, insert, caretInInsert);
    }

    /// <summary>
    /// A footnote mark or reference link at the caret plus its definition at the end of the text, as one change
    /// (the replaced range runs to the end of the text). The number is the next one not used by an existing definition.
    /// </summary>
    private static TextEdit WithDefinition(string text, CompletionContext context, int caret, string mark, string definitionPattern, string definition, bool caretInDefinition)
    {
        var number = System.Text.RegularExpressions.Regex.Matches(text, definitionPattern, System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max() + 1;
        var newLine = MarkdownLines.NewLine(text);

        var (markText, markCaret) = SlashMenu.ResolveCaret(string.Format(mark, number));
        var body = (markText + text[caret..]).TrimEnd('\r', '\n');
        var lastLine = body[(body.LastIndexOf('\n') + 1)..];
        var separator = lastLine.StartsWith('[') && lastLine.Contains("]:") ? newLine : newLine + newLine;

        var insert = body + separator + string.Format(definition, number);
        var selection = context.Start + (caretInDefinition ? insert.Length : markCaret);
        return new TextEdit(context.Start, text.Length - context.Start, insert, selection);
    }

    /// <summary>Inserts the language; when the block is not closed yet, also an empty line for the code and the closing fence.</summary>
    public static TextEdit FenceLanguage(string text, CompletionContext context, int caret, string language)
    {
        var lineEnd = MarkdownLines.LineEnd(text, caret);
        var closed = HasLaterFence(text, lineEnd);
        var insert = closed ? language : language + "\n" + SlashMenu.CaretMarker + "\n" + FenceMarker(text, context.Start);
        var (resolved, caretInInsert) = SlashMenu.ResolveCaret(insert);
        var removeLength = Math.Max(lineEnd, caret) - context.Start;
        return Replace(text, context.Start, removeLength, resolved, closed ? resolved.Length : caretInInsert);
    }

    /// <summary>"[[Ti" becomes "[Title](relative/path.md)"; "](pa" becomes "](relative/path.md)".</summary>
    public static TextEdit DocumentLink(string text, CompletionContext context, int caret, LinkTarget target, string? currentDocumentPath)
    {
        // The completion offers all the documents.
        var path = DocumentLinks.RelativePath(currentDocumentPath, target.Path);
        if (context.Kind == CompletionKind.DocumentLinkTitle)
        {
            var end = text.AsSpan(caret).StartsWith("]]") ? caret + 2 : caret;
            var title = target.Title.Replace("[", "\\[").Replace("]", "\\]");
            return Replace(text, context.Start, end - context.Start, $"[{title}]({path})", $"[{title}]({path})".Length);
        }

        var closing = caret < text.Length && text[caret] == ')';
        return Replace(text, context.Start, caret - context.Start, closing ? path : path + ")", path.Length + 1);
    }

    private static TextEdit Replace(string text, int offset, int removeLength, string insert, int caretInInsert)
    {
        var newLine = MarkdownLines.NewLine(text);
        if (newLine != "\n")
        {
            caretInInsert += insert[..caretInInsert].Count(c => c == '\n');
            insert = insert.Replace("\n", newLine);
        }
        return new TextEdit(offset, removeLength, insert, offset + caretInInsert);
    }

    // The closing fence matches the opening one ("```" or "~~~").
    private static string FenceMarker(string text, int languageStart)
    {
        var lineStart = MarkdownLines.LineStart(text, languageStart);
        var fence = text[lineStart..languageStart].Trim();
        return fence.Length >= 3 ? fence : "```";
    }

    private static bool HasLaterFence(string text, int lineEnd)
    {
        var position = lineEnd;
        while (position < text.Length)
        {
            var next = text.IndexOf('\n', position);
            if (next < 0)
            {
                return false;
            }
            var start = next + 1;
            if (start < text.Length && MarkdownLines.IsFenceLine(text[start..MarkdownLines.LineEnd(text, start)]))
            {
                return true;
            }
            position = start;
        }
        return false;
    }
}
