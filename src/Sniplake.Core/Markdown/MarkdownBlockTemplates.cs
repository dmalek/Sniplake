namespace Sniplake.Core.Markdown;

/// <summary>The kinds of block the "+" between two pieces of a document offers.</summary>
public enum MarkdownBlockKind
{
    Paragraph,
    Heading1,
    Heading2,
    Heading3,
    BulletItem,
    NumberedItem,
    TaskItem,
    Quote,
    Code,
    Mermaid,
    Table,
    Rule,
}

/// <summary>The starting text of a new block of each kind (the user completes it in the edit window).</summary>
public static class MarkdownBlockTemplates
{
    public static IReadOnlyList<MarkdownBlockKind> All { get; } = Enum.GetValues<MarkdownBlockKind>();

    /// <summary>The Markdown a new block of the kind starts from.</summary>
    public static string For(MarkdownBlockKind kind) => kind switch
    {
        MarkdownBlockKind.Heading1 => "# ",
        MarkdownBlockKind.Heading2 => "## ",
        MarkdownBlockKind.Heading3 => "### ",
        MarkdownBlockKind.BulletItem => "- ",
        MarkdownBlockKind.NumberedItem => "1. ",
        MarkdownBlockKind.TaskItem => "- [ ] ",
        MarkdownBlockKind.Quote => "> ",
        MarkdownBlockKind.Code => "```\n\n```",
        MarkdownBlockKind.Mermaid => "```mermaid\ngraph TD\n    A --> B\n```",
        MarkdownBlockKind.Table => "| Column 1 | Column 2 |\n| --- | --- |\n|  |  |",
        MarkdownBlockKind.Rule => "---",
        _ => string.Empty,
    };

    /// <summary>The key of the label in the strings files: <c>block_kind_&lt;name&gt;</c>.</summary>
    public static string LabelKey(MarkdownBlockKind kind) => "block_kind_" + kind.ToString().ToLowerInvariant();
}
