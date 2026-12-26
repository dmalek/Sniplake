using System.Text;
using Markdig.Helpers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Sniplake.Core.Markdown;

/// <summary>
/// The notes between a person and an AI agent that are written into a document: a paragraph that begins with <c>[!TOAI]</c>
/// (the person writes to the AI) or <c>[!FROMAI]</c> (the AI writes to the person), alone or as the first paragraph of a quote.
/// The preview shows such a block as a note: the marker is taken out of the text and the block gets classes
/// (<c>note</c> and <c>note-toai</c> / <c>note-fromai</c>) that the page styles (<see cref="Css"/>), with the title and the icon.
/// The Markdown itself is never changed.
/// </summary>
internal static class AiNoteMarkers
{
    private const string ToAiMarker = "[!TOAI]";
    private const string FromAiMarker = "[!FROMAI]";

    /// <summary>The styles of the notes (light page); the title is written by the page, so it needs no extra element.</summary>
    internal const string Css = """
        .note, .markdown-alert-toai, .markdown-alert-fromai { margin: .8em 0; padding: 6px 12px 8px; background: #fff9e0; border-left: 4px solid #e9cf6a; border-radius: 0 6px 6px 0; color: #3b3a33; font-style: normal; }
        .note > :first-child, .markdown-alert-toai > :first-child, .markdown-alert-fromai > :first-child { margin-top: 0; } .note > :last-child, .markdown-alert-toai > :last-child, .markdown-alert-fromai > :last-child { margin-bottom: 0; }
        .note:before, .markdown-alert-toai:before, .markdown-alert-fromai:before { display: block; margin-bottom: 2px; padding-left: 20px; font-weight: 700; font-size: .9em; color: #8a6d00; background: no-repeat left center / 14px 14px; }
        .note-toai:before, .markdown-alert-toai:before { content: 'To AI'; background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'%3E%3Cpath fill='%238a6d00' d='M2.01 21 23 12 2.01 3 2 10l15 2-15 2z'/%3E%3C/svg%3E"); }
        .note-fromai:before, .markdown-alert-fromai:before { content: 'From AI'; background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'%3E%3Cpath fill='%238a6d00' d='M19 9l1.25-2.75L23 5l-2.75-1.25L19 1l-1.25 2.75L15 5l2.75 1.25L19 9zm-7.5.5L9 4 6.5 9.5 1 12l5.5 2.5L9 20l2.5-5.5L17 12l-5.5-2.5zM19 15l-1.25 2.75L15 19l2.75 1.25L19 23l1.25-2.75L23 19l-2.75-1.25L19 15z'/%3E%3C/svg%3E"); }
        """;

    /// <summary>The colours of the notes on a dark page, to add after <see cref="Css"/>.</summary>
    internal const string DarkCss = """
        .note, .markdown-alert-toai, .markdown-alert-fromai { background: #2c2a1c; border-left-color: #8f7b2e; color: #e8e4d0; }
        .note:before, .markdown-alert-toai:before, .markdown-alert-fromai:before { color: #e3c766; }
        .note-toai:before, .markdown-alert-toai:before { background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'%3E%3Cpath fill='%23e3c766' d='M2.01 21 23 12 2.01 3 2 10l15 2-15 2z'/%3E%3C/svg%3E"); }
        .note-fromai:before, .markdown-alert-fromai:before { background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'%3E%3Cpath fill='%23e3c766' d='M19 9l1.25-2.75L23 5l-2.75-1.25L19 1l-1.25 2.75L15 5l2.75 1.25L19 9zm-7.5.5L9 4 6.5 9.5 1 12l5.5 2.5L9 20l2.5-5.5L17 12l-5.5-2.5zM19 15l-1.25 2.75L15 19l2.75 1.25L19 23l1.25-2.75L23 19l-2.75-1.25L19 15z'/%3E%3C/svg%3E"); }
        """;

    /// <summary>Marks the notes among the top-level blocks of <paramref name="document"/>.</summary>
    public static void Apply(MarkdownDocument document)
    {
        foreach (var block in document)
        {
            switch (block)
            {
                case ParagraphBlock paragraph:
                    Mark(paragraph, paragraph);
                    break;
                case QuoteBlock { Count: > 0 } quote when quote[0] is ParagraphBlock first:
                    Mark(first, quote);
                    break;
            }
        }
    }

    private static void Mark(ParagraphBlock paragraph, Block target)
    {
        if (paragraph.Inline is not { } inline || inline.FirstChild is not LiteralInline)
        {
            return;
        }

        // The marker may be split over several literals ("[", "!TOAI", "]"), so the text is gathered from the leading ones.
        var literals = new List<LiteralInline>();
        var text = new StringBuilder();
        for (var child = inline.FirstChild; child is LiteralInline literal && text.Length < FromAiMarker.Length; child = child.NextSibling)
        {
            literals.Add(literal);
            text.Append(literal.Content.ToString());
        }

        var gathered = text.ToString();
        string kind;
        int length;
        if (gathered.StartsWith(ToAiMarker, StringComparison.OrdinalIgnoreCase))
        {
            (kind, length) = ("note-toai", ToAiMarker.Length);
        }
        else if (gathered.StartsWith(FromAiMarker, StringComparison.OrdinalIgnoreCase))
        {
            (kind, length) = ("note-fromai", FromAiMarker.Length);
        }
        else
        {
            return;
        }

        foreach (var literal in literals)
        {
            var content = literal.Content.ToString();
            if (length >= content.Length)
            {
                length -= content.Length;
                literal.Remove();
            }
            else
            {
                literal.Content = new StringSlice(content[length..]);
                length = 0;
            }

            if (length == 0)
            {
                break;
            }
        }

        // What stays starts after the marker: drop the space (or the line break, when the marker stood alone on its line).
        if (inline.FirstChild is LiteralInline rest)
        {
            var trimmed = rest.Content.ToString().TrimStart();
            if (trimmed.Length == 0)
            {
                rest.Remove();
            }
            else
            {
                rest.Content = new StringSlice(trimmed);
            }
        }

        if (inline.FirstChild is LineBreakInline lineBreak)
        {
            lineBreak.Remove();
        }

        var attributes = target.GetAttributes();
        attributes.AddClass("note");
        attributes.AddClass(kind);
    }
}
