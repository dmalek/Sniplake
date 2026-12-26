namespace Sniplake.Core.Markdown;

/// <summary>The style sheets of the <see cref="MarkdownTheme"/> values: added after the base CSS (and, for the dark page, after the dark colours).</summary>
internal static class MarkdownThemeCss
{
    private const string Paper = """
        body { font-family: Georgia, 'Times New Roman', serif; font-size: 16px; line-height: 1.7; max-width: 44em; margin: 24px auto; padding: 0 16px; }
        h1, h2, h3 { font-weight: 500; line-height: 1.3; margin: 1.4em 0 .5em; } h1 { font-size: 1.9em; border-bottom: 0; }
        p, ul, ol { margin: .8em 0; }
        blockquote { margin: 1.2em 0; padding: 0 1.2em; font-style: italic; color: #555; border-left: 2px solid #b8b8b8; }
        code, pre { font-size: 14px; }
        table { margin: 1.2em 0; } th { background: transparent; border-width: 0 0 2px 0; } td { border-width: 0 0 1px 0; }
        """;

    private const string PaperDark = """
        blockquote { color: #B4BDD0; border-left-color: #4A5575; }
        th, td { border-color: #3A4560; }
        """;

    private const string Docs = """
        body { font-family: -apple-system, 'Segoe UI', Helvetica, Arial, sans-serif; font-size: 15px; line-height: 1.6; }
        h1, h2 { border-bottom: 1px solid #d8dee4; padding-bottom: .3em; } h1 { font-size: 2em; } h2 { font-size: 1.5em; }
        blockquote { margin: 1em 0; padding: .5em 1em; color: #1f3a5f; background: #eef4ff; border-left: 4px solid #3b82f6; border-radius: 0 6px 6px 0; }
        blockquote > :first-child { margin-top: 0; } blockquote > :last-child { margin-bottom: 0; }
        pre { border-radius: 6px; } code { border-radius: 4px; }
        th, td { padding: 6px 13px; } th { font-weight: 600; } tr:nth-child(even) td { background: #f6f8fa; }
        """;

    private const string DocsDark = """
        h1, h2 { border-bottom-color: #262E3E; }
        blockquote { color: #C9D6F2; background: #1C2740; border-left-color: #6FA0FF; }
        tr:nth-child(even) td { background: #1B2232; }
        """;

    private const string Compact = """
        body { font-size: 12.5px; line-height: 1.35; margin: 8px 12px; }
        h1, h2, h3 { margin: .7em 0 .25em; } h1 { font-size: 1.4em; } h2 { font-size: 1.2em; } h3 { font-size: 1.05em; }
        p, ul, ol { margin: .35em 0; }
        blockquote { margin: .35em 0; padding: 0 8px; border-left-width: 3px; }
        .note, .markdown-alert-toai, .markdown-alert-fromai { margin: .35em 0; padding: 3px 8px 4px; border-left-width: 3px; }
        pre { padding: 5px 8px; } pre, code { font-size: 12px; }
        th, td { padding: 2px 7px; }
        """;

    /// <summary>The CSS of <paramref name="theme"/>; empty for <see cref="MarkdownTheme.Default"/>. <paramref name="dark"/> gives the colours for the dark page, to add after the light part.</summary>
    public static string For(MarkdownTheme theme, bool dark) => (theme, dark) switch
    {
        (MarkdownTheme.Paper, false) => Paper,
        (MarkdownTheme.Paper, true) => PaperDark,
        (MarkdownTheme.Docs, false) => Docs,
        (MarkdownTheme.Docs, true) => DocsDark,
        (MarkdownTheme.Compact, false) => Compact,
        _ => string.Empty,
    };
}
