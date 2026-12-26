using Sniplake.Core.Localization;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Layout;

namespace Sniplake.ViewModels.Editor;

/// <summary>
/// The editor area of the main window: it holds the one <see cref="DocumentEditorViewModel"/> of the main window and opens
/// the document chosen in the list in it. Editor windows have editors of their own.
/// </summary>
public sealed class EditorPaneViewModel : PaneViewModel
{
    private readonly DocumentListPaneViewModel _documents;

    public EditorPaneViewModel(WorkspaceContext workspace, DocumentListPaneViewModel documents, Dialogs.IDialogService? dialogs = null)
        : base(MainLayout.Editor, Loc.T("layout.editor"), order: 3, width: null, minWidth: 240)
    {
        _documents = documents;
        Editor = new DocumentEditorViewModel(workspace, dialogs);

        _documents.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DocumentListPaneViewModel.SelectedItem))
            {
                if (_documents.SelectedItem is { IsBin: true } deleted)
                {
                    _selectionVersion++;
                    // A deleted document is not opened: the editor only says what it is and how to get it back.
                    _ = Editor.ShowMessageAsync(Loc.F("bin.previewBanner", deleted.Title, deleted.Preview, deleted.UpdatedText));
                }
                else
                {
                    _ = OpenSelectedAsync();
                }
            }
        };
    }

    private int _selectionVersion;

    /// <summary>
    /// An empty selection is acted on only if it lasts: refreshing the list after a save replaces the row of the open document, so the
    /// selection is empty for a moment and then comes back. Closing and reading the document again would make the editor stutter.
    /// </summary>
    private async Task OpenSelectedAsync()
    {
        var version = ++_selectionVersion;
        if (_documents.SelectedItem is null)
        {
            await Task.Delay(150);
            if (version != _selectionVersion)
            {
                return;
            }
        }

        await Editor.OpenAsync(_documents.SelectedItem);
    }

    /// <summary>The editor of the main window.</summary>
    public DocumentEditorViewModel Editor { get; }
}
