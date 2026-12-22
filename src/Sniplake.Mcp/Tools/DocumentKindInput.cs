using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

/// <summary>
/// The document kind of a project document as the assistant sees it: always one of the fixed English keys, whatever the
/// language Sniplake shows. The kind is the document's own <c>_kind</c> field; a document without one has
/// no kind.
/// </summary>
public static class DocumentKindInput
{
    /// <summary>
    /// Null when nothing was given; otherwise the kind. The kinds a project uses are read from the focused project
    /// (nothing lists them in the tool descriptions), so an unknown kind is answered with that project's kinds.
    /// </summary>
    public static async Task<DocumentKind?> ParseAsync(McpSession session, string? text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var project = session.TryGetProject();
        var info = project is null ? null : await project.ReadProjectInfoAsync(cancellationToken);
        return Resolve(text, project is not null, info);
    }

    /// <summary>
    /// A kind by its key, or, when a project is in focus, by the label the project gave it, whatever the case.
    /// Whether the project has turned the kind on is checked where the kind is used (<see cref="RequireEnabled"/>).
    /// </summary>
    /// <exception cref="McpException">The text is not a kind.</exception>
    public static DocumentKind Resolve(string text, bool projectInFocus, ProjectInfo? info)
    {
        var wanted = text.Trim();
        foreach (var kind in DocumentKinds.Ordered)
        {
            if (DocumentKinds.Key(kind).Equals(wanted, StringComparison.OrdinalIgnoreCase))
            {
                return kind;
            }
        }

        if (projectInFocus)
        {
            foreach (var kind in ProjectKinds.Enabled(info))
            {
                if (ProjectKinds.SettingOf(info, kind)?.Label?.Equals(wanted, StringComparison.OrdinalIgnoreCase) == true)
                {
                    return kind;
                }
            }

            throw new McpException($"That is not a kind of this project. The kinds it uses: {ProjectKindList(info)}");
        }

        throw new McpException("No project is in focus, and the kinds are defined per project: focus one (focus_project) and read get_workspace focus.kinds.");
    }

    /// <summary>The kinds the focused project uses, for <c>get_workspace</c>: key, the user's label and what it is for.</summary>
    public static List<object> ListOf(ProjectInfo? info) =>
        ProjectKinds.Enabled(info)
            .Select(kind => (object)new
            {
                key = DocumentKinds.Key(kind),
                label = ProjectKinds.SettingOf(info, kind)?.Label is { Length: > 0 } l ? l : null,
                purpose = ProjectKinds.PurposeOf(info, kind),
            })
            .ToList();

    /// <summary>The key of the kind of a project document (its own <c>_kind</c>); null for a document without one.</summary>
    public static string? KeyOf(Document document) =>
        DocumentKindField.Get(document) is { } kind ? DocumentKinds.Key(kind) : null;

    /// <summary>Fails with advice when the project does not use the kind.</summary>
    /// <exception cref="McpException">The kind is not turned on in this project.</exception>
    public static void RequireEnabled(ProjectInfo? info, DocumentKind kind)
    {
        if (!ProjectKinds.IsEnabled(info, kind))
        {
            throw new McpException(
                $"The kind '{DocumentKinds.Key(kind)}' is not turned on in this project. Only the user can turn it on "
                + $"(Sniplake: project properties). Tell the user, or use one of the kinds this project has: {ProjectKindList(info)}");
        }
    }

    /// <summary>The kinds the project uses, one per entry: key and what it is for (so a different kind can be chosen without asking again).</summary>
    private static string ProjectKindList(ProjectInfo? info)
    {
        var enabled = ProjectKinds.Enabled(info);
        return enabled.Count == 0
            ? "none (the project has no document kinds)."
            : string.Join("; ", enabled.Select(kind => $"{DocumentKinds.Key(kind)} ({ProjectKinds.PurposeOf(info, kind)})")) + ".";
    }
}
