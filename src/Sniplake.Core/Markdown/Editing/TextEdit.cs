namespace Sniplake.Core.Markdown.Editing;

/// <summary>
/// One change to the editor text: replace <paramref name="RemoveLength"/> characters at <paramref name="Offset"/> with
/// <paramref name="Insert"/>, then select <paramref name="SelectionLength"/> characters starting at
/// <paramref name="SelectionStart"/> (offsets refer to the text after the change; length 0 is a plain caret).
/// </summary>
public sealed record TextEdit(int Offset, int RemoveLength, string Insert, int SelectionStart, int SelectionLength = 0)
{
    /// <summary>Applies the change to a string (used by tests; the editor applies it to its document).</summary>
    public string ApplyTo(string text) => text[..Offset] + Insert + text[(Offset + RemoveLength)..];
}
