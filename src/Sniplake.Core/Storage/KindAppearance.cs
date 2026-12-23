using System.Text.RegularExpressions;

namespace Sniplake.Core.Storage;

/// <summary>
/// The icons a document kind can have, as neutral keys (stored in <c>.sniplake-project.json</c>; every UI maps them to its own icon set,
/// so the file does not depend on WPF). An unknown key is never an error: the kind shows the generic icon or its default.
/// </summary>
public static class KindIcons
{
    /// <summary>Shown when nothing better is known (for example a node that has no kind).</summary>
    public const string Generic = "folder";

    /// <summary>All keys, the defaults of the built-in kinds first.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        "note", "document-search", "document-list", "task-list", "branch-fork", "checkmark-circle", "checkmark-starburst",
        "folder", "lightbulb", "bookmark", "flag", "star", "calendar", "chat", "beaker", "shield", "code", "book", "target",
        "warning", "clipboard-task", "gavel", "people",
    ];

    public static bool IsKnown(string? key) =>
        !string.IsNullOrWhiteSpace(key) && All.Contains(key.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The key as it is written in <see cref="All"/> (the file may hold another letter case), or null when it is not one of them.</summary>
    public static string? Normalize(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : All.FirstOrDefault(k => k.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>The icons a folder inside a project can have: the variants of the folder icon (neutral keys, like <see cref="KindIcons"/>).</summary>
public static class FolderIcons
{
    /// <summary>The plain folder, shown when nothing else is chosen.</summary>
    public const string Default = KindIcons.Generic;

    public static IReadOnlyList<string> All { get; } =
    [
        "folder", "folder-open", "folder-multiple", "folder-document", "folder-search", "folder-link", "folder-zip",
        "folder-mail", "folder-people", "folder-person", "folder-lightning", "folder-sync", "folder-arrow-right",
        "folder-arrow-up", "folder-prohibited",
    ];

    /// <summary>The key as it is written in <see cref="All"/> (the file may hold another letter case), or null when it is not one of them.</summary>
    public static string? Normalize(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : All.FirstOrDefault(k => k.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>The colour of a kind in <c>.sniplake-project.json</c>: <c>#RRGGBB</c>, nothing else (the text ends up in a UI, so it is checked).</summary>
public static partial class KindColors
{
    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    /// <summary>The colour in upper case (<c>#2F7CF6</c>), or null when the text is not a <c>#RRGGBB</c> colour.</summary>
    public static string? Normalize(string? color) =>
        color is not null && HexColor().IsMatch(color.Trim()) ? color.Trim().ToUpperInvariant() : null;
}
