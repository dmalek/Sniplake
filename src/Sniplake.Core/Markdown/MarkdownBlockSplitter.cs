using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Syntax;

namespace Sniplake.Core.Markdown;

/// <summary>One piece of a document that has an author: a block, or one item of a list.</summary>
/// <param name="Block">The parsed block (the preview puts its marks on it).</param>
/// <param name="Text">The Markdown the block was written as.</param>
public sealed record MarkdownUnit(Block Block, string Text);

/// <summary>
/// Cuts a Markdown text into the pieces whose authors are followed: the blocks of the top level (paragraph, heading, table,
/// fenced code, quote...), where a list is cut further into its items (the items of a list are written by different people
/// more often than the whole list). The preview uses the same cut to put the marks on its HTML, so both must parse alike.
/// </summary>
public static class MarkdownBlockSplitter
{
    // The same extensions as the preview renderer: the blocks must be the same ones.
    internal static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    /// <summary>The Markdown of every piece, in order.</summary>
    public static IReadOnlyList<string> Split(string markdown) =>
        Units(Markdig.Markdown.Parse(markdown, Pipeline), markdown).Select(u => u.Text).ToList();

    /// <summary>The pieces of an already parsed document (<paramref name="markdown"/> is the text it was parsed from).</summary>
    public static IReadOnlyList<MarkdownUnit> Units(MarkdownDocument document, string markdown)
    {
        var units = new List<MarkdownUnit>();
        foreach (var block in document)
        {
            if (block is LinkReferenceDefinitionGroup or FootnoteGroup)
            {
                continue;
            }

            if (block is ListBlock list)
            {
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    Add(units, item, markdown);
                }
            }
            else
            {
                Add(units, block, markdown);
            }
        }

        return units;
    }

    private static void Add(List<MarkdownUnit> units, Block block, string markdown)
    {
        var start = block.Span.Start;
        var end = block.Span.End;
        if (start < 0 || end < start || end >= markdown.Length)
        {
            return; // a block without a source (it cannot be told apart from the others)
        }

        units.Add(new MarkdownUnit(block, markdown.Substring(start, end - start + 1).TrimEnd()));
    }
}
