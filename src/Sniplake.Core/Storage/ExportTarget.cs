namespace Sniplake.Core.Storage;

/// <summary>The formats a document can be exported in.</summary>
public enum ExportFormat
{
    Markdown,
    Html,
    Pdf,

    /// <summary>The Markdown file exactly as it is stored by Sniplake: the header (frontmatter) and the text.</summary>
    MarkdownFile,
}

/// <summary>Where and how a document is exported: the format, the folder the file is written to and, for HTML, the look of the page.</summary>
public sealed record ExportTarget(ExportFormat Format, string Folder, Markdown.MarkdownTheme Theme = Markdown.MarkdownTheme.Default)
{
    public string Extension => Format switch
    {
        ExportFormat.Html => ".html",
        ExportFormat.Pdf => ".pdf",
        _ => DocumentFileName.Extension,
    };
}
