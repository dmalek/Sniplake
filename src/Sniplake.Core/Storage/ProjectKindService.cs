using System.Text;

namespace Sniplake.Core.Storage;

/// <summary>
/// Turns the document kinds of a project on and off and keeps their settings in <c>.sniplake-project.json</c>. A kind is not tied to a
/// folder: a document carries its kind in its own <c>_kind</c> field, so turning a kind on or off never touches the folders.
/// </summary>
public sealed class ProjectKindService
{
    private readonly RootFolderPaths _paths;
    private readonly ProjectInfoService _projectInfo;

    public ProjectKindService(RootFolderPaths paths, ProjectInfoService projectInfo)
    {
        _paths = paths;
        _projectInfo = projectInfo;
    }

    /// <summary>Turns a kind on: records it in <c>.sniplake-project.json</c> and makes sure the kind's template exists.</summary>
    public async Task EnableAsync(string project, DocumentKind kind, CancellationToken cancellationToken = default)
    {
        var info = await _projectInfo.GetAsync(project, cancellationToken);
        if (DocumentKinds.HasTemplate(kind))
        {
            await EnsureTemplateAsync(kind, cancellationToken);
        }

        if (!ProjectKinds.IsEnabled(info, kind))
        {
            // A kind that is turned on comes last in the list.
            var kinds = ProjectKinds.Arrange(info.Kinds, ProjectKinds.Enabled(info).Append(kind));
            await _projectInfo.WriteAsync(project, info with { Kinds = kinds }, cancellationToken);
        }
    }

    /// <summary>
    /// Makes the project match the kinds in <paramref name="desired"/>: turns on the ones that are checked and not on yet, turns
    /// off the ones that are on and no longer checked, saves the order of the kinds and creates the templates of the kinds in the
    /// project that are missing. This is what saving the project's properties does.
    /// </summary>
    public async Task ApplyAsync(string project, ProjectInfo desired, CancellationToken cancellationToken = default)
    {
        var current = await _projectInfo.GetAsync(project, cancellationToken);
        foreach (var kind in DocumentKinds.Ordered)
        {
            var want = ProjectKinds.IsEnabled(desired, kind);
            var have = ProjectKinds.IsEnabled(current, kind);
            if (want && !have)
            {
                await EnableAsync(project, kind, cancellationToken);
            }
            else if (!want && have)
            {
                await DisableAsync(project, kind, cancellationToken);
            }
        }

        await SetOrderAsync(project, ProjectKinds.InOrder(desired), cancellationToken);
        await EnsureTemplatesAsync(project, cancellationToken);
    }

    /// <summary>
    /// Saves the order of the kinds: the kinds that are on are listed in the order of <paramref name="order"/> (the ones left out
    /// follow in their current order). The position in the list in <c>.sniplake-project.json</c> is the order.
    /// </summary>
    public async Task SetOrderAsync(string project, IReadOnlyList<DocumentKind> order, CancellationToken cancellationToken = default)
    {
        var info = await _projectInfo.GetAsync(project, cancellationToken);
        var current = ProjectKinds.Enabled(info);
        var arranged = order.Where(current.Contains).Concat(current).Distinct();
        await _projectInfo.WriteAsync(project, info with { Kinds = ProjectKinds.Arrange(info.Kinds, arranged) }, cancellationToken);
    }

    /// <summary>Turns a kind off: its entry (label, description, icon, colour) is removed from the project. Documents of that kind keep it.</summary>
    public async Task DisableAsync(string project, DocumentKind kind, CancellationToken cancellationToken = default)
    {
        var info = await _projectInfo.GetAsync(project, cancellationToken);
        if (!ProjectKinds.IsEnabled(info, kind))
        {
            return;
        }

        var kinds = ProjectKinds.Arrange(info.Kinds, ProjectKinds.Enabled(info).Where(k => k != kind));
        await _projectInfo.WriteAsync(project, info with { Kinds = kinds }, cancellationToken);
    }

    /// <summary>
    /// Saves the description, icon and colour of a kind that is turned on. Nothing, an invalid value or the default of the kind
    /// is stored as nothing (null), so the file only holds what the person changed. The name is not touched.
    /// </summary>
    /// <exception cref="InvalidOperationException">The kind is not turned on in the project.</exception>
    public async Task SetAppearanceAsync(
        string project, DocumentKind kind, string? purpose, string? icon, string? color, CancellationToken cancellationToken = default)
    {
        var info = await _projectInfo.GetAsync(project, cancellationToken);
        if (ProjectKinds.SettingOf(info, kind) is not { } setting)
        {
            throw new InvalidOperationException($"The kind '{DocumentKinds.Key(kind)}' is not turned on in this project.");
        }

        var defaults = DocumentKinds.Of(kind);
        var cleanIcon = KindIcons.Normalize(icon);
        var cleanColor = KindColors.Normalize(color);
        await SaveSettingAsync(
            project, info, kind,
            setting with
            {
                Purpose = ProjectKinds.CleanPurpose(purpose),
                Icon = cleanIcon is not null && !cleanIcon.Equals(defaults.Icon, StringComparison.Ordinal) ? cleanIcon : null,
                Color = cleanColor is not null && !cleanColor.Equals(defaults.Color, StringComparison.Ordinal) ? cleanColor : null,
            },
            cancellationToken);
    }

    private async Task SaveSettingAsync(
        string project, ProjectInfo info, DocumentKind kind, ProjectKindSetting setting, CancellationToken cancellationToken)
    {
        var kinds = new Dictionary<string, ProjectKindSetting>(info.Kinds ?? [], StringComparer.OrdinalIgnoreCase)
        {
            [DocumentKinds.Key(kind)] = setting,
        };
        await _projectInfo.WriteAsync(project, info with { Kinds = kinds }, cancellationToken);
    }

    /// <summary>
    /// Creates the templates that the kinds turned on in the project need and that are missing from <c>templates/</c>
    /// (a template that is already there is the user's and stays).
    /// </summary>
    public async Task EnsureTemplatesAsync(string project, CancellationToken cancellationToken = default)
    {
        var info = await _projectInfo.GetAsync(project, cancellationToken);
        foreach (var kind in ProjectKinds.Enabled(info))
        {
            if (DocumentKinds.HasTemplate(kind))
            {
                await EnsureTemplateAsync(kind, cancellationToken);
            }
        }
    }

    // An existing template of that name is the user's and is left as it is.
    private async Task EnsureTemplateAsync(DocumentKind kind, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.Templates);
        var path = Path.Combine(_paths.Templates, DocumentKinds.TemplateFileName(kind));
        if (!File.Exists(path))
        {
            await File.WriteAllTextAsync(path, DocumentKinds.TemplateText(kind), new UTF8Encoding(false), cancellationToken);
        }
    }
}
