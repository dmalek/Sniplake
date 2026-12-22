namespace Sniplake.Core.Markdown.Editing;

/// <summary>Line and fenced-code-block helpers shared by the editing features.</summary>
internal static class MarkdownLines
{
    public static int LineStart(string text, int position) =>
        position == 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;

    /// <summary>Offset of the end of the line containing <paramref name="position"/>, before its line break.</summary>
    public static int LineEnd(string text, int position)
    {
        var end = text.IndexOf('\n', position);
        if (end < 0)
        {
            return text.Length;
        }
        return end > 0 && text[end - 1] == '\r' && end - 1 >= position ? end - 1 : end;
    }

    public static string NewLine(string text) => text.Contains("\r\n") ? "\r\n" : "\n";

    public static bool IsFenceLine(string line)
    {
        var t = line.AsSpan().TrimStart();
        return t.StartsWith("```") || t.StartsWith("~~~");
    }

    /// <summary>Whether the line starting at <paramref name="lineStart"/> is inside a fenced code block (fence lines before it are unbalanced).</summary>
    public static bool IsInsideFence(string text, int lineStart)
    {
        var inside = false;
        var position = 0;
        while (position < lineStart)
        {
            var end = LineEnd(text, position);
            if (IsFenceLine(text[position..Math.Min(end, lineStart)]))
            {
                inside = !inside;
            }
            var next = text.IndexOf('\n', position);
            if (next < 0)
            {
                break;
            }
            position = next + 1;
        }
        return inside;
    }
}
