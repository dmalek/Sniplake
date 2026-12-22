namespace Sniplake.Core.Markdown.Editing;

/// <summary>Automatic closing of brackets and backticks while typing (with no selection).</summary>
public static class BracketPairing
{
    /// <summary>
    /// The change for typing <paramref name="typed"/> at <paramref name="caret"/>, or null for the editor's normal
    /// behaviour: an opening "(", "[", "{" or "`" inserts the pair; a closing character that is already next to the
    /// caret is typed over. Triple backticks (a code fence) are never paired.
    /// </summary>
    public static TextEdit? TypeChar(string text, int caret, char typed)
    {
        var next = caret < text.Length ? text[caret] : '\0';
        var previous = caret > 0 ? text[caret - 1] : '\0';

        if (typed is ')' or ']' or '}' or '`' && next == typed)
        {
            return new TextEdit(caret, 0, string.Empty, caret + 1);
        }

        var closer = typed switch { '(' => ')', '[' => ']', '{' => '}', '`' => '`', _ => '\0' };
        if (closer == '\0' || !(next == '\0' || char.IsWhiteSpace(next) || next is ')' or ']' or '}'))
        {
            return null;
        }
        if (typed == '`' && (char.IsLetterOrDigit(previous) || previous == '`'))
        {
            return null;
        }

        return new TextEdit(caret, 0, new string([typed, closer]), caret + 1);
    }
}
