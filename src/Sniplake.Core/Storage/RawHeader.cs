namespace Sniplake.Core.Storage;

/// <summary>
/// Splits the text of a file into its header (the <c>---</c> block at the top, with the blank line after it) and the body, without
/// touching a character of either: <c>Header + Body</c> is always the text again. For the pages that edit only the body and keep the
/// header exactly as it is (templates, actions).
/// </summary>
public static class RawHeader
{
    private const string Delimiter = "---";

    public static (string Header, string Body) Split(string text)
    {
        var start = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;
        var position = start;
        if (!ReadLine(text, ref position, out var first) || first.TrimEnd() != Delimiter)
        {
            return (string.Empty, text);
        }

        while (ReadLine(text, ref position, out var line))
        {
            if (line.TrimEnd() != Delimiter)
            {
                continue;
            }

            // A single blank line after the closing delimiter belongs to the header (the serializer writes it).
            var end = position;
            if (ReadLine(text, ref end, out var blank) && blank.TrimEnd('\r').Length == 0)
            {
                position = end;
            }

            return (text[..position], text[position..]);
        }

        return (string.Empty, text); // opening delimiter without a closing one: all of it is text
    }

    /// <summary>Reads the next line without its line break; <paramref name="position"/> moves past the break.</summary>
    private static bool ReadLine(string text, ref int position, out string line)
    {
        line = string.Empty;
        if (position >= text.Length)
        {
            return false;
        }

        var newline = text.IndexOf('\n', position);
        if (newline < 0)
        {
            line = text[position..];
            position = text.Length;
        }
        else
        {
            line = text[position..newline];
            position = newline + 1;
        }

        return true;
    }
}
