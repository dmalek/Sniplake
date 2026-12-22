namespace Sniplake.Core.Markdown.Editing;

/// <summary>Wrapping the selection in Markdown markers: typing "*", "`" or "[" over a selection, Ctrl+B / Ctrl+I / Ctrl+K.</summary>
public static class SelectionWrapping
{
    /// <summary>
    /// Typing <paramref name="typed"/> over a non-empty selection wraps it instead of replacing it: "*" and "_" for
    /// emphasis (typed twice: bold), "`" for code, "~" for strikethrough, "[" for a link. Null for any other
    /// character or an empty selection. The wrapped text stays selected so the same character can be typed again.
    /// </summary>
    public static TextEdit? WrapTyped(string text, int start, int length, char typed)
    {
        if (length <= 0)
        {
            return null;
        }

        return typed switch
        {
            '*' or '_' or '`' or '~' => Surround(text, start, length, typed.ToString(), typed.ToString()),
            '[' => LinkAround(text, start, length),
            _ => null,
        };
    }

    /// <summary>Ctrl+B ("**") and Ctrl+I ("*"): wraps the selection, removes the markers if it already has them, or inserts an empty pair at the caret.</summary>
    public static TextEdit Toggle(string text, int start, int length, string marker)
    {
        if (length == 0)
        {
            return new TextEdit(start, 0, marker + marker, start + marker.Length);
        }

        var m = marker.Length;
        var selected = text.Substring(start, length);
        var surrounded = start >= m && start + length + m <= text.Length
            && text.AsSpan(start - m, m).SequenceEqual(marker)
            && text.AsSpan(start + length, m).SequenceEqual(marker)
            && !(m == 1 && marker == "*" && ((start - m > 0 && text[start - m - 1] == '*') || (start + length + m < text.Length && text[start + length + m] == '*')));
        if (surrounded)
        {
            return new TextEdit(start - m, length + 2 * m, selected, start - m, length);
        }

        if (length >= 2 * m && selected.StartsWith(marker, StringComparison.Ordinal) && selected.EndsWith(marker, StringComparison.Ordinal)
            && !(m == 1 && selected.StartsWith("**", StringComparison.Ordinal)))
        {
            var inner = selected[m..^m];
            return new TextEdit(start, length, inner, start, inner.Length);
        }

        return Surround(text, start, length, marker, marker);
    }

    /// <summary>Ctrl+K: a link around the selection (the caret goes into the parentheses), around nothing (caret in the brackets), or with a selected address as the target.</summary>
    public static TextEdit Link(string text, int start, int length)
    {
        if (length == 0)
        {
            return new TextEdit(start, 0, "[]()", start + 1);
        }

        var selected = text.Substring(start, length);
        if (IsAddress(selected))
        {
            return new TextEdit(start, length, $"[]({selected})", start + 1);
        }
        return LinkAround(text, start, length);
    }

    private static TextEdit Surround(string text, int start, int length, string open, string close) =>
        new(start, length, open + text.Substring(start, length) + close, start + open.Length, length);

    private static TextEdit LinkAround(string text, int start, int length)
    {
        var insert = "[" + text.Substring(start, length) + "]()";
        return new TextEdit(start, length, insert, start + insert.Length - 1);
    }

    private static bool IsAddress(string text) =>
        text.Length > 4 && !text.Any(char.IsWhiteSpace)
        && (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("www.", StringComparison.OrdinalIgnoreCase));
}
