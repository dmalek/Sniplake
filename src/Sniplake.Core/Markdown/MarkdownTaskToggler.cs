using Markdig;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;

namespace Sniplake.Core.Markdown;

/// <summary>Flips task-list checkboxes (<c>[ ]</c> / <c>[x]</c>) in Markdown text, numbered the way the preview renders them.</summary>
public static class MarkdownTaskToggler
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    /// <summary>
    /// Returns the text with the <paramref name="index"/>-th (zero based) checkbox toggled, or null if there is no such
    /// checkbox. Only the one character between the brackets changes.
    /// </summary>
    public static string? Toggle(string markdown, int index)
    {
        if (index < 0)
        {
            return null;
        }

        var document = Markdig.Markdown.Parse(markdown, Pipeline);
        var task = document.Descendants<TaskList>().ElementAtOrDefault(index);
        if (task is null)
        {
            return null;
        }

        var mark = task.Span.Start + 1; // between '[' and ']'
        if (mark >= markdown.Length || markdown[task.Span.Start] != '[')
        {
            return null;
        }

        return string.Concat(markdown.AsSpan(0, mark), task.Checked ? " " : "x", markdown.AsSpan(mark + 1));
    }
}
