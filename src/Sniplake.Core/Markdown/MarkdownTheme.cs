namespace Sniplake.Core.Markdown;

/// <summary>How a rendered document looks (fonts, spacing, quotes, tables); chosen separately for the preview and for the HTML export.</summary>
public enum MarkdownTheme
{
    /// <summary>The plain look of Sniplake.</summary>
    Default,

    /// <summary>Serif text, generous spacing and a narrow column: for reading long analyses and specifications.</summary>
    Paper,

    /// <summary>Documentation look: ruled headings, tinted quotes, striped tables.</summary>
    Docs,

    /// <summary>Smaller text and tight spacing, for dense documents.</summary>
    Compact,
}
