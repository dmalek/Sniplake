namespace Sniplake.Core.Settings;

/// <summary>
/// Rules for the MCP settings that the application and the MCP server must agree on: the tag is what marks the documents
/// the assistant may touch, and it is fixed, not a setting.
/// </summary>
public static class McpSettingsRules
{
    /// <summary>The tag that marks the documents the assistant may edit; the same for every workspace.</summary>
    public const string DocumentTag = "AI";

    /// <summary>A tag needs some text and no comma (tags are listed with commas) or control character such as a line break.</summary>
    public static bool IsValidTag(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) && !tag.Any(c => c == ',' || char.IsControl(c));
}
