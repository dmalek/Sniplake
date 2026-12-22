using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Settings;

namespace Sniplake.ViewModels.Dialogs;

/// <summary>The export dialog: the format and the folder a document is written to. The folder and format used last are offered again.</summary>
public sealed partial class ExportViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;

    public ExportViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;
        Formats =
        [
            new(ExportFormat.Markdown, Loc.T("export.markdownContent")),
            new(ExportFormat.MarkdownFile, Loc.T("export.markdownFile")),
            new(ExportFormat.Html, "HTML (.html)"),
        ];
        Themes = MarkdownThemeChoice.All();
        _selectedTheme = Themes.FirstOrDefault(choice => choice.Value == LastExport.Theme) ?? Themes[0];
        _folder = LastExport.Folder ?? string.Empty;
        _selectedFormat = Formats.FirstOrDefault(choice => choice.Format == LastExport.Format) ?? Formats[0];
    }

    public string Title { get; } = Loc.T("export.title");

    public string FormatLabel { get; } = Loc.T("handOff.exportFormat");

    public string FolderLabel { get; } = Loc.T("handOff.exportFolder");

    public string BrowseLabel { get; } = Loc.T("handOff.browse");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    public IReadOnlyList<ExportFormatChoice> Formats { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTheme))]
    private ExportFormatChoice _selectedFormat;

    public string ThemeLabel { get; } = Loc.T("export.theme");

    public IReadOnlyList<MarkdownThemeChoice> Themes { get; }

    [ObservableProperty]
    private MarkdownThemeChoice _selectedTheme;

    /// <summary>The look matters only for an HTML file.</summary>
    public bool ShowTheme => SelectedFormat.Format == ExportFormat.Html;

    [ObservableProperty]
    private string _folder;

    public async Task BrowseAsync()
    {
        if (await _dialogs.PickFolderAsync(FolderLabel) is { } folder)
        {
            Folder = folder;
        }
    }

    /// <summary>The target chosen, or null when no folder was chosen (the person is asked for it first).</summary>
    public async Task<ExportTarget?> BuildAsync()
    {
        if (!Directory.Exists(Folder))
        {
            await BrowseAsync(); // an export needs a destination: ask for it now
            if (!Directory.Exists(Folder))
            {
                return null;
            }
        }

        LastExport.Folder = Folder;
        LastExport.Format = SelectedFormat.Format;
        LastExport.Theme = SelectedTheme.Value;
        return new ExportTarget(SelectedFormat.Format, Folder, ShowTheme ? SelectedTheme.Value : default);
    }
}
