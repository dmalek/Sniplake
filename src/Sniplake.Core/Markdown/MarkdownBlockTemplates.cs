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
    NoteToAi,
}

/// <summary>The starting text of a new block of each kind (the user completes it in the edit window).</summary>
public static class MarkdownBlockTemplates
{
    /// <summary>The kinds in the order of the menu: the note to the AI comes first, the rest as declared.</summary>
    public static IReadOnlyList<MarkdownBlockKind> All { get; } =
        [MarkdownBlockKind.NoteToAi, .. Enum.GetValues<MarkdownBlockKind>().Where(k => k != MarkdownBlockKind.NoteToAi)];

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
        MarkdownBlockKind.NoteToAi => "> [!TOAI]\n> ",
        _ => string.Empty,
    };

    /// <summary>The name of the icon (see the icon converter of the app) that shows the kind in the menu.</summary>
    public static string IconName(MarkdownBlockKind kind) => kind switch
    {
        MarkdownBlockKind.Heading1 => "text-header-1",
        MarkdownBlockKind.Heading2 => "text-header-2",
        MarkdownBlockKind.Heading3 => "text-header-3",
        MarkdownBlockKind.BulletItem => "text-bullet-list",
        MarkdownBlockKind.NumberedItem => "text-number-list",
        MarkdownBlockKind.TaskItem => "checkbox-checked",
        MarkdownBlockKind.Quote => "text-quote",
        MarkdownBlockKind.Code => "code",
        MarkdownBlockKind.Mermaid => "flow",
        MarkdownBlockKind.Table => "table",
        MarkdownBlockKind.Rule => "line-horizontal",
        MarkdownBlockKind.NoteToAi => "sparkle",
        _ => "text-paragraph",
    };

    /// <summary>The key of the label in the strings files: <c>block_kind_&lt;name&gt;</c>.</summary>
    public static string LabelKey(MarkdownBlockKind kind) => "block_kind_" + kind.ToString().ToLowerInvariant();
}
