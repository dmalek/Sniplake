using System.ComponentModel;
using Avalonia.Controls;
using Sniplake.Core.Localization;
using Sniplake.Dialogs;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Editor;

namespace Sniplake.Editor;

/// <summary>
/// A document in a window of its own. It works separately from the main window: its own editor, its own unsaved text, and it
/// stays open when the main window is closed. Closing it with unsaved changes asks whether to save them.
/// </summary>
public partial class EditorWindow : Window
{
    private readonly DocumentEditorViewModel _editor;
    private readonly IDialogService _dialogs;
    private bool _closeApproved;

    public EditorWindow()
        : this(null!)
    {
    }

    public EditorWindow(DocumentEditorViewModel editor)
    {
        InitializeComponent();
        _editor = editor;
        _dialogs = new DialogService(() => this);
        DataContext = editor;
        if (editor is not null)
        {
            editor.PropertyChanged += OnEditorChanged;
            UpdateTitle();
        }
    }

    public bool IsDirty => _editor.IsDirty;

    public Task<bool> TrySaveAsync() => _editor.TrySaveAsync();

    /// <summary>Closes the window without asking about unsaved changes (the caller has dealt with them).</summary>
    public void CloseWithoutAsking()
    {
        _closeApproved = true;
        Close();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentEditorViewModel.DocumentTitle) or nameof(DocumentEditorViewModel.IsDirty) or nameof(DocumentEditorViewModel.HasDocument))
        {
            UpdateTitle();
        }
    }

    private void UpdateTitle() =>
        Title = _editor.HasDocument ? (_editor.IsDirty ? "• " : string.Empty) + _editor.DocumentTitle + " – Sniplake" : "Sniplake";

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeApproved || _editor is not { IsDirty: true })
        {
            return;
        }

        e.Cancel = true; // decided after the question
        var answer = await _dialogs.ConfirmOrCancelAsync(Loc.T("editorWindow.closeTitle"), Loc.F("editorWindow.closeBody", _editor.DocumentTitle));
        if (answer is null || (answer == true && !await _editor.TrySaveAsync()))
        {
            return; // stays open (a failed save shows its message in the editor)
        }

        _closeApproved = true;
        Close();
    }
}
