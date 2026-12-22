using System.Text.RegularExpressions;

namespace Sniplake.Core.Markdown.Editing;

public enum CompletionKind
{
    /// <summary>"/" at the start of a line.</summary>
    Slash,

    /// <summary>The language after an opening code fence.</summary>
    FenceLanguage,

    /// <summary>"[[" followed by part of a document title.</summary>
    DocumentLinkTitle,

    /// <summary>"](" followed by part of a path or title.</summary>
    DocumentLinkPath,
}

/// <param name="Start">Offset where the replaced part begins: the "/" , the start of the language, the "[[", or just after "](".</param>
/// <param name="Query">What the user has typed so far (between <paramref name="Start"/> and the caret, without the "/", "[[" or "](").</param>
public sealed record CompletionContext(CompletionKind Kind, int Start, string Query);

public static partial class CompletionDetector
{
    private const int MaxQueryLength = 60;

    /// <summary>What can be completed at <paramref name="caret"/>, or null when nothing applies (also inside fenced code, except for the fence's own language).</summary>
    public static CompletionContext? Detect(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var lineStart = MarkdownLines.LineStart(text, caret);
        var before = text[lineStart..caret];
        var insideFence = MarkdownLines.IsInsideFence(text, lineStart);

        var fence = FenceStart().Match(before);
        if (fence.Success)
        {
            return insideFence ? null : new CompletionContext(CompletionKind.FenceLanguage, lineStart + fence.Groups["lang"].Index, fence.Groups["lang"].Value);
        }
        if (insideFence)
        {
            return null;
        }

        var slash = SlashStart().Match(before);
        if (slash.Success)
        {
            return new CompletionContext(CompletionKind.Slash, lineStart + slash.Groups["slash"].Index, slash.Groups["query"].Value);
        }

        var wiki = before.LastIndexOf("[[", StringComparison.Ordinal);
        if (wiki >= 0 && IsOpenQuery(before.AsSpan(wiki + 2), allowSpaces: true))
        {
            return new CompletionContext(CompletionKind.DocumentLinkTitle, lineStart + wiki, before[(wiki + 2)..]);
        }

        var path = before.LastIndexOf("](", StringComparison.Ordinal);
        if (path >= 0 && IsOpenQuery(before.AsSpan(path + 2), allowSpaces: false))
        {
            return new CompletionContext(CompletionKind.DocumentLinkPath, lineStart + path + 2, before[(path + 2)..]);
        }

        return null;
    }

    private static bool IsOpenQuery(ReadOnlySpan<char> query, bool allowSpaces) =>
        query.Length <= MaxQueryLength
        && query.IndexOfAny(")]") < 0
        && (allowSpaces || query.IndexOfAny(" \t") < 0);

    [GeneratedRegex(@"^[ \t]*(?:`{3,}|~{3,})(?<lang>[A-Za-z0-9#+_-]*)$")]
    private static partial Regex FenceStart();

    [GeneratedRegex(@"^[ \t]*(?<slash>/)(?<query>[A-Za-z0-9#+_-]*)$")]
    private static partial Regex SlashStart();
}
