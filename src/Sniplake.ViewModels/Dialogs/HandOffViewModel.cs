using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Settings;

namespace Sniplake.ViewModels.Dialogs;

/// <summary>The answer of the hand-off dialog: the hand-off and, when the person also wants the document as a file, the format and folder.</summary>
public sealed record HandOffAnswer(HandOff HandOff, ExportTarget? Export);

/// <summary>One choice of the export format.</summary>
public sealed record ExportFormatChoice(ExportFormat Format, string Name);

/// <summary>
/// The hand-off dialog: why a document went, where it went and whether it comes back, and optionally an export of the document
/// as a file. Nothing is required. The fields start empty for a first hand-off and with the current values for an existing one.
/// </summary>
public sealed partial class HandOffViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;

    public HandOffViewModel(HandOff? current, IEnumerable<string> purposes, IEnumerable<string> places, IDialogService dialogs)
    {
        _dialogs = dialogs;
        Purposes = purposes.ToList();
        Places = places.ToList();
        Formats =
        [
            new(ExportFormat.Markdown, "Markdown (.md)"),
            new(ExportFormat.Html, "HTML (.html)"),
        ];

        _for = current?.For ?? string.Empty;
        _to = current?.To ?? string.Empty;
        _expectReturn = current?.ExpectReturn ?? false;
        Themes = MarkdownThemeChoice.All();
        _selectedTheme = Themes.FirstOrDefault(choice => choice.Value == LastExport.Theme) ?? Themes[0];
        _folder = LastExport.Folder ?? string.Empty;
        _selectedFormat = Formats.FirstOrDefault(choice => choice.Format == LastExport.Format) ?? Formats[0];
    }

    public string Title { get; } = Loc.T("handOff.title");

    public string Hint { get; } = Loc.T("handOff.hint");

    public string ForLabel { get; } = Loc.T("handOff.for");

    public string ForTip { get; } = Loc.T("handOff.forHint");

    public string ToLabel { get; } = Loc.T("status.outTo");

    public string ToTip { get; } = Loc.T("status.outToHint");

    public string ReturnLabel { get; } = Loc.T("handOff.return");

    public string ExportLabel { get; } = Loc.T("handOff.export");

    public string FormatLabel { get; } = Loc.T("handOff.exportFormat");

    public string FolderLabel { get; } = Loc.T("handOff.exportFolder");

    public string BrowseLabel { get; } = Loc.T("handOff.browse");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    /// <summary>What was used before comes first, then the fixed purposes.</summary>
    public IReadOnlyList<string> Purposes { get; }

    public IReadOnlyList<string> Places { get; }

    public IReadOnlyList<ExportFormatChoice> Formats { get; }

    [ObservableProperty]
    private string _for;

    [ObservableProperty]
    private string _to;

    [ObservableProperty]
    private bool _expectReturn;

    [ObservableProperty]
    private bool _exportAlso;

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

    /// <summary>
    /// What the person entered, or null when the export was chosen but no folder was (the person is asked for it first). Remembers the
    /// folder and format for the next time.
    /// </summary>
    public async Task<HandOffAnswer?> BuildAsync()
    {
        ExportTarget? export = null;
        if (ExportAlso)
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
            export = new ExportTarget(SelectedFormat.Format, Folder, ShowTheme ? SelectedTheme.Value : default);
        }

        return new HandOffAnswer(new HandOff(For.Trim(), To.Trim(), ExpectReturn), export);
    }
}
