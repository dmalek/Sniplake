using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;

namespace Sniplake.ViewModels.Settings;

/// <summary>One choice of the theme box.</summary>
public sealed record ThemeChoice(AppTheme Value, string Name);

/// <summary>One choice of the look of rendered documents.</summary>
public sealed record MarkdownThemeChoice(MarkdownTheme Value, string Name)
{
    /// <summary>All the looks, named in the language of the interface.</summary>
    public static IReadOnlyList<MarkdownThemeChoice> All() =>
    [
        new(MarkdownTheme.Default, Loc.T("settings.mdThemeDefault")),
        new(MarkdownTheme.Paper, Loc.T("settings.mdThemePaper")),
        new(MarkdownTheme.Docs, Loc.T("settings.mdThemeDocs")),
        new(MarkdownTheme.Compact, Loc.T("settings.mdThemeCompact")),
    ];
}

/// <summary>One choice of the default document filter.</summary>
public sealed record FilterChoice(string Value, string Name);

/// <summary>One choice of the default editor mode.</summary>
public sealed record OpenModeChoice(DocumentOpenMode Value, string Name);

/// <summary>
/// The application settings, laid out like the Windows app but only with what this version has: the language, the theme and the
/// tag of the documents the AI may change. Nothing is written until <see cref="SaveAsync"/>.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly WorkspaceSession _session;

    public SettingsViewModel(WorkspaceSession session)
    {
        _session = session;
        var settings = session.Settings;
        _selectedLanguage = Languages.First(language => language.Code == Loc.Normalize(settings.Language));
        _selectedTheme = Themes.First(theme => theme.Value == settings.Theme);
        _selectedPreviewTheme = MarkdownThemes.First(choice => choice.Value == settings.PreviewTheme);
        _mcpTag = settings.McpDocumentTag;
        var filter = StatusFilters.Resolve(settings.DefaultStatusFilter, settings.DefaultFilterAnyStatus);
        // A single status saved by an earlier version is no longer offered: it counts as the open documents.
        _selectedFilter = Filters.FirstOrDefault(choice => choice.Value == filter) ?? Filters[0];
        _selectedOpenMode = OpenModes.First(choice => choice.Value == settings.DocumentOpenMode);
        _autoSave = settings.AutoSave;
    }

    public string WindowTitle { get; } = Loc.T("settings.windowTitle");

    public string SectionGeneral { get; } = Loc.T("settings.general");

    public string SectionAppearance { get; } = Loc.T("settings.appearance");

    public string SectionMcp { get; } = Loc.T("settings.mcp");

    public string LanguageLabel { get; } = Loc.T("settings.language");

    public string LanguageHint { get; } = Loc.T("settings.languageDesc");

    public IReadOnlyList<LanguageInfo> Languages { get; } = Loc.Languages;

    [ObservableProperty]
    private LanguageInfo _selectedLanguage;

    public string ThemeLabel { get; } = Loc.T("settings.theme");

    public string ThemeHint { get; } = Loc.T("settings.themeDesc");

    public IReadOnlyList<ThemeChoice> Themes { get; } =
    [
        new(AppTheme.System, Loc.T("settings.themeSystem")),
        new(AppTheme.Light, Loc.T("settings.themeLight")),
        new(AppTheme.Dark, Loc.T("settings.themeDark")),
    ];

    [ObservableProperty]
    private ThemeChoice _selectedTheme;

    public string PreviewThemeLabel { get; } = Loc.T("settings.previewTheme");

    public string PreviewThemeHint { get; } = Loc.T("settings.previewThemeDesc");

    /// <summary>The looks of a rendered document.</summary>
    public IReadOnlyList<MarkdownThemeChoice> MarkdownThemes { get; } = MarkdownThemeChoice.All();

    [ObservableProperty]
    private MarkdownThemeChoice _selectedPreviewTheme;

    /// <summary>The look of the preview chosen in the window.</summary>
    public MarkdownTheme PreviewTheme => SelectedPreviewTheme.Value;

    public string FilterLabel { get; } = Loc.T("settings.defaultFilter");

    public string FilterHint { get; } = Loc.T("settings.defaultFilterDesc");

    /// <summary>The filters of the document list: the groups of statuses, any status, or one status.</summary>
    public IReadOnlyList<FilterChoice> Filters { get; } =
    [
        new(StatusFilters.NotClosed, Loc.T("status.filter.notClosed")),
        new(StatusFilters.NotObsolete, Loc.T("status.filter.notObsolete")),
        new(string.Empty, Loc.T("status.filter.all")),
    ];

    [ObservableProperty]
    private FilterChoice _selectedFilter;

    public string OpenModeLabel { get; } = Loc.T("settings.noteMode");

    public string OpenModeHint { get; } = Loc.T("settings.noteModeDesc");

    public IReadOnlyList<OpenModeChoice> OpenModes { get; } =
    [
        new(DocumentOpenMode.NotSet, Loc.T("settings.modeNotSet")),
        new(DocumentOpenMode.Edit, Loc.T("settings.modeEdit")),
        new(DocumentOpenMode.Preview, Loc.T("settings.modePreview")),
        new(DocumentOpenMode.BlockEdit, Loc.T("settings.modeBlockEdit")),
    ];

    [ObservableProperty]
    private OpenModeChoice _selectedOpenMode;

    public string AutoSaveLabel { get; } = Loc.T("settings.autoSave");

    public string AutoSaveHint { get; } = Loc.T("settings.autoSaveDesc");

    /// <summary>Documents are saved by themselves while they are edited.</summary>
    [ObservableProperty]
    private bool _autoSave;

    public string McpTagLabel { get; } = Loc.T("mcp.tag");

    public string McpTagHint { get; } = Loc.T("mcp.tagDesc");

    public string McpPrivacyNote { get; } = Loc.T("mcp.privacyNote");

    /// <summary>The tag of the documents the AI creates and may change; empty means it may not write at all.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(McpTagWarning), nameof(HasMcpTagWarning), nameof(CanSave))]
    private string _mcpTag;

    /// <summary>Why the tag cannot be used (a comma or a line break in it); empty while it can.</summary>
    public string McpTagWarning => McpSettingsRules.IsRejectedTag(McpTag) ? Loc.T("mcp.tagInvalid") : string.Empty;

    public bool HasMcpTagWarning => McpTagWarning.Length > 0;

    public bool CanSave => !HasMcpTagWarning;

    public string SaveLabel { get; } = Loc.T("common.save");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    /// <summary>What went wrong when saving; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = string.Empty;

    public bool HasError => Error.Length > 0;

    /// <summary>The theme the window was opened with (the application applies the new one when it changed).</summary>
    public AppTheme Theme => SelectedTheme.Value;

    /// <summary>
    /// Writes the choices to settings.json (on top of what is there now, so nothing else is lost) and into the settings of the open
    /// workspace. False when they could not be saved; <see cref="Error"/> then says why.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        if (!CanSave || _session.SettingsService is not { } service)
        {
            return false;
        }

        try
        {
            var latest = await service.LoadAsync();
            Apply(latest);
            await service.SaveAsync(latest);
            Apply(_session.Settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = Loc.F("settings.saveFailed", ex.Message);
            return false;
        }
    }

    private void Apply(AppSettings settings)
    {
        settings.Language = SelectedLanguage.Code;
        settings.Theme = SelectedTheme.Value;
        settings.PreviewTheme = SelectedPreviewTheme.Value;
        settings.McpDocumentTag = McpTag.Trim();
        settings.DefaultStatusFilter = SelectedFilter.Value;
        settings.DocumentOpenMode = SelectedOpenMode.Value;
        settings.AutoSave = AutoSave;
    }
}
