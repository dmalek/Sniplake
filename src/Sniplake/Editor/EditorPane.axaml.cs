using System.ComponentModel;
using Avalonia.Controls;
using Sniplake.ViewModels.Editor;

namespace Sniplake.Editor;

/// <summary>
/// The view of <see cref="DocumentEditorViewModel"/>: the header of the document (title, status, type, tags, hand-off) and the toolbar
/// around the Markdown editor that documents, templates and actions share (<see cref="MarkdownEditorView"/>).
/// </summary>
public partial class EditorPane : UserControl
{
    private DocumentEditorViewModel? _viewModel;

    public EditorPane()
    {
        InitializeComponent();
        // The keys of the editor also work while the focus is on the buttons of the toolbar.
        KeyDown += (_, e) => Surface.HandleKey(e);
        DataContextChanged += (_, _) => _viewModel = DataContext as DocumentEditorViewModel;
    }

    private void OnTagsFlyoutOpening(object? sender, EventArgs e) => _viewModel?.RefreshTagChoices();
}
