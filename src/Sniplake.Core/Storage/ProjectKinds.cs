namespace Sniplake.Core.Storage;

/// <summary>Which document kinds a project uses, and how they look. Pure functions over <see cref="ProjectInfo"/>.</summary>
public static class ProjectKinds
{
    /// <summary>The setting of a kind, or null when the project does not use it.</summary>
    public static ProjectKindSetting? SettingOf(ProjectInfo? info, DocumentKind kind) =>
        info?.Kinds is { } kinds && kinds.TryGetValue(DocumentKinds.Key(kind), out var setting) ? setting : null;

    /// <summary>Whether the project uses the kind (it is turned on).</summary>
    public static bool IsEnabled(ProjectInfo? info, DocumentKind kind) => SettingOf(info, kind) is not null;

    /// <summary>Longest purpose the user can give a kind (it is told to the assistant, so it stays short).</summary>
    public const int MaxPurposeLength = 300;

    /// <summary>What the kind is for: the project's own text (trimmed, without control characters, at most <see cref="MaxPurposeLength"/>), else the default.</summary>
    public static string PurposeOf(ProjectInfo? info, DocumentKind kind) =>
        OwnPurposeOf(info, kind) ?? DocumentKinds.Purpose(kind);

    /// <summary>
    /// The text the project itself gives for the kind (cleaned as in <see cref="PurposeOf"/>), or null when it gives none: the UI then
    /// shows its translated default description instead of the English default for the assistant.
    /// </summary>
    public static string? OwnPurposeOf(ProjectInfo? info, DocumentKind kind) => CleanPurpose(SettingOf(info, kind)?.Purpose);

    /// <summary>A purpose as it is kept: trimmed, without control characters, at most <see cref="MaxPurposeLength"/> long; null when nothing is left.</summary>
    public static string? CleanPurpose(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var clean = new string(text.Where(c => !char.IsControl(c) || c == ' ').ToArray()).Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= MaxPurposeLength ? clean : clean[..MaxPurposeLength];
    }

    /// <summary>The icon key of the kind: the project's own when it is a known one, else the default of the kind.</summary>
    public static string IconOf(ProjectInfo? info, DocumentKind kind) =>
        KindIcons.Normalize(SettingOf(info, kind)?.Icon) ?? DocumentKinds.Of(kind).Icon;

    /// <summary>The colour (<c>#RRGGBB</c>) of the kind: the project's own when it is valid, else the default of the kind.</summary>
    public static string ColorOf(ProjectInfo? info, DocumentKind kind) =>
        KindColors.Normalize(SettingOf(info, kind)?.Color) ?? DocumentKinds.Of(kind).Color;

    /// <summary>The kinds the project uses (turned on), in the order of the list in <c>.sniplake-project.json</c>: the position in the list is the order.</summary>
    public static IReadOnlyList<DocumentKind> Enabled(ProjectInfo? info) =>
        info?.Kinds is { } kinds
            ? kinds.Keys.Select(key => DocumentKinds.TryFromKey(key, out var kind) ? (DocumentKind?)kind : null)
                .OfType<DocumentKind>().Distinct().ToList()
            : [];

    /// <summary>All kinds: the ones that are on in their order, then the ones that are off in the default order.</summary>
    public static IReadOnlyList<DocumentKind> InOrder(ProjectInfo? info) =>
        Enabled(info).Concat(DocumentKinds.Ordered.Except(Enabled(info))).ToList();

    /// <summary>
    /// The list of kinds to save: the kinds in <paramref name="enabledInOrder"/>, in that order, each with its setting from
    /// <paramref name="current"/> (or a new one). Kinds that are not in <paramref name="enabledInOrder"/> are left out (turned off).
    /// </summary>
    public static Dictionary<string, ProjectKindSetting> Arrange(
        IReadOnlyDictionary<string, ProjectKindSetting>? current, IEnumerable<DocumentKind> enabledInOrder)
    {
        var result = new Dictionary<string, ProjectKindSetting>();
        foreach (var kind in enabledInOrder.Distinct())
        {
            var key = DocumentKinds.Key(kind);
            result[key] = current is not null && current.TryGetValue(key, out var setting) ? setting : new ProjectKindSetting();
        }

        return result;
    }
}
