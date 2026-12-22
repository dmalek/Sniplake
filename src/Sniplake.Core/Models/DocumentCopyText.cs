namespace Sniplake.Core.Models;

/// <summary>Decides which text is copied or pasted for a document.</summary>
public static class DocumentCopyText
{
    private const string Fence = "```";

    /// <summary>
    /// If the document content is exactly one fenced code block, only the code (without the fences and language tag);
    /// otherwise the whole content without surrounding blank lines.
    /// </summary>
    public static string Get(Document document)
    {
        var content = document.Content.Trim('\r', '\n').TrimEnd();
        return TryGetSingleCodeBlock(content, out var code) ? code : content;
    }

    private static bool TryGetSingleCodeBlock(string content, out string code)
    {
        code = string.Empty;

        var lines = content.ReplaceLineEndings("\n").Split('\n');
        if (lines.Length < 2
            || !lines[0].StartsWith(Fence, StringComparison.Ordinal)
            || lines[^1].Trim() != Fence)
        {
            return false;
        }

        // Another fence in between means there is more than one block (or text between blocks).
        var inner = lines[1..^1];
        if (inner.Any(line => line.TrimStart().StartsWith(Fence, StringComparison.Ordinal)))
        {
            return false;
        }

        code = string.Join('\n', inner);
        return true;
    }
}
