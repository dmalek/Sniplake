namespace Sniplake.Core.Models;

/// <summary>A document template: header fields with default values and starting content, both with placeholders.</summary>
public sealed class DocumentTemplate
{
    /// <summary>File name in <c>templates/</c>, e.g. <c>sql-query.md</c>.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Display name from the <c>_name</c> field, or the file name without extension.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Header fields as written in the template (without <c>_</c> fields, except the document keys such as <c>_title</c>), placeholders not yet replaced.</summary>
    public OrderedDictionary<string, object?> Fields { get; set; } = new();

    /// <summary>Name of the field that is copied by default (the <c>_default</c> field); null if none.</summary>
    public string? DefaultField { get; set; }

    public string Content { get; set; } = string.Empty;
}

public static class DocumentTemplateExtensions
{
    /// <summary>
    /// A template is simple only when its body is nothing but <c>{{content}}</c> (blanks and empty lines ignored);
    /// a heading, a code block, a task stub, text around it or another placeholder makes it structured.
    /// Fields are not part of the body and do not count.
    /// </summary>
    public static bool IsStructured(this DocumentTemplate template) =>
        !string.Concat(template.Content.Where(c => !char.IsWhiteSpace(c))).Equals("{{content}}", StringComparison.Ordinal);

    /// <summary>
    /// The <c>{{content}}</c> place is inside a fenced code block (<c>```sql</c> ... <c>```</c>): whatever is typed there is code
    /// and goes in as it is, so asking for a text makes sense even though the template is structured. This is the dialog's rule;
    /// <see cref="IsStructured"/> (what the MCP server tells assistants) is not affected.
    /// </summary>
    public static bool PutsContentInCodeBlock(this DocumentTemplate template)
    {
        string? fence = null; // the fence that opened the block we are in: ``` or ~~~
        foreach (var raw in template.Content.Split('\n'))
        {
            var line = raw.Trim();
            var marker = line.StartsWith("```", StringComparison.Ordinal) ? "```" : line.StartsWith("~~~", StringComparison.Ordinal) ? "~~~" : null;
            if (marker is not null)
            {
                fence = fence is null ? marker : fence == marker ? null : fence;
                continue;
            }

            if (fence is not null && line.Contains("{{content}}", StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
