using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>Compares two versions of a project's properties (what the project properties dialog edits).</summary>
public static class ProjectInfoChanges
{
    /// <summary>Whether the properties differ: name, description, used statuses, the recycle bin and history switches, the kinds that are on, their order, and the description, icon and colour of each kind.</summary>
    public static bool Differ(ProjectInfo current, ProjectInfo edited) =>
        current.Name != edited.Name || current.Description != edited.Description
        || !ProjectStatuses.EnabledOf(current).SequenceEqual(ProjectStatuses.EnabledOf(edited))
        || current.RecycleBinEnabled != edited.RecycleBinEnabled || current.HistoryEnabled != edited.HistoryEnabled
        || DocumentKinds.Ordered.Any(k => ProjectKinds.IsEnabled(current, k) != ProjectKinds.IsEnabled(edited, k))
        || !ProjectKinds.InOrder(current).SequenceEqual(ProjectKinds.InOrder(edited))
        || DocumentKinds.Ordered.Any(k => AppearanceOf(current, k) != AppearanceOf(edited, k));

    private static (string?, string?, string?) AppearanceOf(ProjectInfo info, DocumentKind kind) =>
        ProjectKinds.SettingOf(info, kind) is { } s ? (s.Purpose, s.Icon, s.Color) : (null, null, null);
}
