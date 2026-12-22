namespace Sniplake.Core.Models;

/// <summary>One fenced code block of a document: its code and the text that describes it.</summary>
/// <param name="Language">The text after the opening fence (<c>sql</c>), empty if none.</param>
/// <param name="Title">The last line of text before the block (without Markdown markers), empty if none.</param>
/// <param name="Code">The code without the fences.</param>
public sealed record DocumentCodeBlock(string Language, string Title, string Code);

/// <summary>Finds the fenced code blocks (<c>```</c> or <c>~~~</c>) in the Markdown content of a document.</summary>
public static class DocumentCodeBlocks
{
    private const int MaxTitleLength = 80;

    /// <summary>The non-empty code blocks in the order they appear.</summary>
    public static IReadOnlyList<DocumentCodeBlock> Get(string content)
    {
        var blocks = new List<DocumentCodeBlock>();
        var code = new List<string>();
        string? marker = null;      // the fence that opened the current block
        var language = string.Empty;
        var title = string.Empty;   // the last text line outside code, for the next block
        var currentTitle = string.Empty;

        foreach (var line in content.ReplaceLineEndings("\n").Split('\n'))
        {
            var trimmed = line.TrimStart();
            var isFence = trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);

            if (marker is null)
            {
                if (isFence)
                {
                    marker = trimmed[..3];
                    language = trimmed[3..].Trim().Split(' ', '\t')[0].Trim('`', '~', '{', '}');
                    currentTitle = title;
                    title = string.Empty;
                    code.Clear();
                }
                else if (trimmed.Length > 0)
                {
                    title = CleanTitle(trimmed);
                }
                continue;
            }

            if (isFence && trimmed.StartsWith(marker, StringComparison.Ordinal) && trimmed.Trim(marker[0]).Length == 0)
            {
                AddBlock(blocks, language, currentTitle, code);
                marker = null;
                continue;
            }

            code.Add(line);
        }

        if (marker is not null)
        {
            AddBlock(blocks, language, currentTitle, code); // an unclosed block runs to the end
        }

        return blocks;
    }

    private static void AddBlock(List<DocumentCodeBlock> blocks, string language, string title, List<string> code)
    {
        var text = string.Join('\n', code).Trim('\n').TrimEnd();
        if (text.Length > 0)
        {
            blocks.Add(new DocumentCodeBlock(language, title, text));
        }
    }

    private static string CleanTitle(string line)
    {
        var text = line.TrimStart('#', '>', '-', '*', ' ').TrimEnd(':', ' ');
        return text.Length > MaxTitleLength ? text[..MaxTitleLength] : text;
    }
}
