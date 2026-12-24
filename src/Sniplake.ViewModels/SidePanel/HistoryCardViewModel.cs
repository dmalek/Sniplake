using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.SidePanel;

/// <summary>
/// One row of the version list: when, and who made the change. The commands are those of its context menu and its button (they take
/// the row as the parameter); the card sets them.
/// </summary>
public sealed record HistoryRow(HistoryVersion Version, string When, string Author)
{
    public ICommand? OpenCommand { get; init; }

    public ICommand? RestoreCommand { get; init; }

    public string OpenLabel { get; init; } = string.Empty;

    public string RestoreLabel { get; init; } = string.Empty;
}

/// <summary>
/// The saved versions of the open project document, newest first. A version can be opened read only in a window of its own;
/// restoring it (after the person confirmed) puts its text into the editor as an unsaved change (nothing is written to disk until
/// the person saves). The list is read again after every save, because a save adds (or merges into) a version.
/// </summary>
public sealed partial class HistoryCardViewModel : SideCardViewModel
{
    private readonly WorkspaceContext _workspace;
    private readonly DocumentEditorViewModel _editor;
    private readonly IEditorWindowService _windows;
    private readonly IDialogService _dialogs;
    private int _refresh;

    public HistoryCardViewModel(WorkspaceContext workspace, DocumentEditorViewModel editor, IEditorWindowService? windows = null, IDialogService? dialogs = null)
        : base("history", Loc.T("main.sideHistory"), "history")
    {
        _workspace = workspace;
        _editor = editor;
        _windows = windows ?? new NoEditorWindows();
        _dialogs = dialogs ?? new NoDialogs();
        _emptyText = Loc.T("historyPanel.notProject");
        _editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DocumentEditorViewModel.OpenedDocument))
            {
                _ = RefreshAsync();
            }
        };
        _workspace.ExternalChange += (_, e) =>
        {
            if (e.Affects(_editor.OpenedDocument?.RelativePath))
            {
                _ = RefreshAsync(); // another program saved a version of the open document
            }
        };
        _ = RefreshAsync();
    }

    public ObservableCollection<HistoryRow> Rows { get; } = [];

    private static readonly string OpenText = Loc.T("historyPanel.openWindow");

    private static readonly string RestoreText = Loc.T("historyPanel.restore");

    /// <summary>Opens the text of a version, rendered and read only, in a window of its own.</summary>
    [RelayCommand]
    private async Task OpenVersion(HistoryRow? row)
    {
        if (row is null || _workspace.Current is not { } session)
        {
            return;
        }

        try
        {
            var document = await session.History.ReadAsync(row.Version);
            _windows.OpenVersion($"{_editor.DocumentTitle} · {row.When} · {row.Author}", document.Content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentFormatException)
        {
            // the version file is gone or damaged: nothing to show
        }
    }

    /// <summary>Shown instead of the list: not a project document, history off, or no versions yet. Empty while there are versions.</summary>
    [ObservableProperty]
    private string _emptyText;

    /// <summary>The version chosen in the list (a click on a block of the authorship view chooses the one that wrote it).</summary>
    [ObservableProperty]
    private HistoryRow? _selectedRow;

    /// <summary>Puts the text of a version into the editor as an unsaved change, once the person confirmed it.</summary>
    [RelayCommand]
    private async Task RestoreVersion(HistoryRow? row)
    {
        if (row is null || !_editor.HasDocument || _workspace.Current is not { } session)
        {
            return;
        }

        if (!await _dialogs.ConfirmAsync(Loc.T("historyPanel.restoreTitle"), Loc.F("historyPanel.restoreBody", _editor.DocumentTitle, row.When)))
        {
            return;
        }

        try
        {
            _editor.ReplaceText((await session.History.ReadAsync(row.Version)).Content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentFormatException)
        {
            // the version file is gone or damaged: the text stays as it is
        }
    }

    /// <summary>Reads the versions of the open document again.</summary>
    public async Task RefreshAsync()
    {
        var token = ++_refresh;
        var (rows, empty) = await ReadRowsAsync();
        if (token != _refresh)
        {
            return;
        }

        var keep = SelectedRow?.Version.VersionId;
        ShowRows(rows);
        EmptyText = empty;
        SelectedRow = keep is null ? null : Rows.FirstOrDefault(row => row.Version.VersionId == keep);
    }

    /// <summary>
    /// Brings the list to <paramref name="rows"/> changing only what differs, so the rows that stay do not disappear and come back
    /// (a save of the open document reads the list again, and with saving by itself that happens often).
    /// </summary>
    private void ShowRows(IReadOnlyList<HistoryRow> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (i < Rows.Count && Rows[i].Version.VersionId == row.Version.VersionId)
            {
                if (Rows[i].When != row.When || Rows[i].Author != row.Author)
                {
                    Rows[i] = row;
                }
            }
            else
            {
                Rows.Insert(i, row); // a new version (or one that was merged into another); the ones that went away end up below and are cut
            }
        }

        while (Rows.Count > rows.Count)
        {
            Rows.RemoveAt(Rows.Count - 1);
        }
    }

    /// <summary>Chooses the version with this id in the list (the list is read again first: the version may be a new one).</summary>
    public async Task SelectVersionAsync(string versionId)
    {
        await RefreshAsync();
        SelectedRow = Rows.FirstOrDefault(row => row.Version.VersionId == versionId);
    }

    private async Task<(List<HistoryRow> Rows, string Empty)> ReadRowsAsync()
    {
        if (_editor.OpenedDocument is not { } document || _workspace.Current is not { } session
            || DocumentId.Get(document) is not { } id || document.RelativePath is not { } relativePath || session.History.ProjectFolderOf(relativePath) is not { } folder)
        {
            return ([], Loc.T("historyPanel.notProject"));
        }

        try
        {
            if (!await session.History.IsEnabledAsync(document.RelativePath))
            {
                return ([], Loc.T("historyPanel.off"));
            }

            var versions = await session.History.ListAsync(folder, id);
            var rows = versions.Select(v => new HistoryRow(v, Format(v.Updated), Author(v))
            {
                OpenCommand = OpenVersionCommand,
                RestoreCommand = RestoreVersionCommand,
                OpenLabel = OpenText,
                RestoreLabel = RestoreText,
            }).ToList();
            return (rows, rows.Count > 0 ? string.Empty : Loc.T("historyPanel.empty"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ([], Loc.T("historyPanel.empty"));
        }
    }

    private static string Format(DateTime? updated) => updated?.ToString("g") ?? string.Empty;

    private static string Author(HistoryVersion version) => version.Kind switch
    {
        HistoryAuthorKind.Mcp => version.Author.Length > 0 ? Loc.F("history.mcpBy", version.Author) : Loc.T("history.mcp"),
        HistoryAuthorKind.External => Loc.T("history.external"),
        _ => Loc.T("history.you"),
    };
}
