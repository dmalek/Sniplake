using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Sniplake.Core.Markdown;

/// <summary>A heading of a Markdown text: its level (1-6), plain text, position in the source and its order among the headings.</summary>
/// <param name="Index">Zero-based order among all headings; the same order as the h1-h6 elements of the rendered page.</param>
/// <param name="Line">Zero-based line of the heading in the source.</param>
/// <param name="Offset">Character offset of the start of the heading in the source.</param>
public readonly record struct OutlineHeading(int Index, int Level, string Text, int Line, int Offset);

/// <summary>Lists the headings of a Markdown text for the outline panel. Headings inside fenced code are not headings.</summary>
public static class MarkdownOutline
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    /// <summary>The headings in document order (also those inside quotes and lists, as the rendered page has them too).</summary>
    public static IReadOnlyList<OutlineHeading> Parse(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return [];
        }

        var document = Markdig.Markdown.Parse(markdown, Pipeline);
        var result = new List<OutlineHeading>();
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            result.Add(new OutlineHeading(result.Count, heading.Level, TextOf(heading), heading.Line, heading.Span.Start));
        }

        return result;
    }

    // Plain text of the heading: the text of links, emphasis and code without the markup.
    private static string TextOf(HeadingBlock heading)
    {
        var builder = new StringBuilder();
        if (heading.Inline is not null)
        {
            foreach (var inline in heading.Inline.Descendants())
            {
                switch (inline)
                {
                    case LiteralInline literal:
                        builder.Append(literal.Content.ToString());
                        break;
                    case CodeInline code:
                        builder.Append(code.Content);
                        break;
                    case LineBreakInline:
                        builder.Append(' ');
                        break;
                }
            }
        }

        return builder.ToString().Trim();
    }
}
