namespace Sniplake.ViewModels.Editor;

/// <summary>A tag of the open document; <paramref name="IsAi"/> marks the tag the AI tools use for what they may edit.</summary>
public sealed record EditorTagItem(string Text, bool IsAi);
