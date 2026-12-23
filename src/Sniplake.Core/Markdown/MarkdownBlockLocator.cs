using Markdig;
using Markdig.Syntax;

namespace Sniplake.Core.Markdown;

/// <summary>Finds the Markdown segment to show in the quick peek: the selection, or else the top-level block at the caret.</summary>
public static class MarkdownBlockLocator
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    /// <summary>
    /// Returns the source of the segment, or null when the text has nothing to show. A non-empty selection wins;
    /// otherwise it is the top-level block containing <paramref name="caret"/>, or the block before it when the caret
    /// is on a blank line (the first block if there is none before it). Reference-link definitions from the rest of
    /// the text are appended so links in the segment still resolve.
    /// </summary>
    public static string? Find(string markdown, int caret, int selectionLength = 0)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return null;
        }

        caret = Math.Clamp(caret, 0, markdown.Length);
        selectionLength = Math.Clamp(selectionLength, 0, markdown.Length - caret);
        if (selectionLength > 0)
        {
            var selected = markdown.Substring(caret, selectionLength);
            return string.IsNullOrWhiteSpace(selected) ? null : selected;
        }

        var document = Markdig.Markdown.Parse(markdown, Pipeline);
        var blocks = document.Where(b => b is not LinkReferenceDefinitionGroup).ToList();
        if (blocks.Count == 0)
        {
            return null;
        }

        var block = blocks.FirstOrDefault(b => caret >= b.Span.Start && caret <= b.Span.End + 1)
                    ?? blocks.LastOrDefault(b => b.Span.End < caret)
                    ?? blocks[0];

        // A list's span includes its closing line break.
        var text = markdown.Substring(block.Span.Start, block.Span.End - block.Span.Start + 1).TrimEnd();
        var definitions = FindLinkDefinitions(markdown, document, block);
        return definitions.Count == 0 ? text : text + "\n\n" + string.Join("\n", definitions);
    }

    // Link definitions are found in the source (not in the syntax tree, where Markdig may drop them or treat footnotes
    // as such): "[label]: target" lines outside the block shown and outside code. Footnotes ("[^1]: ...") are not links.
    private static readonly System.Text.RegularExpressions.Regex DefinitionLine =
        new(@"^ {0,3}\[(?!\^)[^\]\r\n]+\]:[ \t]*\S.*$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.Multiline);

    private static List<string> FindLinkDefinitions(string markdown, MarkdownDocument document, Block shown)
    {
        var code = document.Descendants<CodeBlock>().ToList();
        return DefinitionLine.Matches(markdown)
            .Where(m => m.Index < shown.Span.Start || m.Index > shown.Span.End)
            .Where(m => !code.Any(c => m.Index >= c.Span.Start && m.Index <= c.Span.End))
            .Select(m => m.Value.TrimEnd())
            .ToList();
    }
}
