namespace Sniplake.Core.Settings;

/// <summary>The result of <see cref="McpSettingsRules.Enforce"/>.</summary>
/// <param name="SwitchedOff">Creating or editing was on and had to be switched off because the tag is not usable.</param>
public readonly record struct McpWriteSwitches(bool AllowCreate, bool AllowEdit, bool SwitchedOff);

/// <summary>
/// Rules for the MCP settings that the settings window and the MCP server must agree on: the assistant may only
/// create or edit documents while a usable tag is set, because the tag is what marks the documents it may touch.
/// </summary>
public static class McpSettingsRules
{
    public const string DefaultTag = "AI";

    /// <summary>The tag without surrounding spaces, or null if it is empty or not usable.</summary>
    public static string? NormalizeTag(string? tag)
    {
        var trimmed = tag?.Trim();
        return IsValidTag(trimmed) ? trimmed : null;
    }

    /// <summary>A tag needs some text and no comma (tags are listed with commas) or control character such as a line break.</summary>
    public static bool IsValidTag(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) && !tag.Any(c => c == ',' || char.IsControl(c));

    /// <summary>Whether text was typed into the tag box that is not usable as a tag (as opposed to the box being empty).</summary>
    public static bool IsRejectedTag(string? tag) => !string.IsNullOrWhiteSpace(tag) && !IsValidTag(tag.Trim());

    /// <summary>Creating and editing stay on only if there is a usable tag; otherwise both go off.</summary>
    public static McpWriteSwitches Enforce(bool allowCreate, bool allowEdit, string? tag)
    {
        if (NormalizeTag(tag) is not null)
        {
            return new McpWriteSwitches(allowCreate, allowEdit, SwitchedOff: false);
        }
        return new McpWriteSwitches(false, false, SwitchedOff: allowCreate || allowEdit);
    }
}
