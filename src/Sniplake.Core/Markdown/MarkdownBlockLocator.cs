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
        var definitions = document.Where(b => b is LinkReferenceDefinitionGroup)
            .SelectMany(g => ((ContainerBlock)g).OfType<LinkReferenceDefinition>())
            .Select(d => markdown.Substring(d.Span.Start, d.Span.End - d.Span.Start + 1))
            .ToList();

        return definitions.Count == 0 ? text : text + "\n\n" + string.Join("\n", definitions);
    }
}
