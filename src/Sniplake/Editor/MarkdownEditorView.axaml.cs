using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Dialogs;
using Sniplake.Preview;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.SidePanel;

namespace Sniplake.Editor;

/// <summary>
/// The one Markdown editor of the app, for documents, templates and actions: the text box with the block preview under it and the
/// full preview in its place. It works on any <see cref="MarkdownEditingViewModel"/>. The text box is the one that changes
/// <c>Text</c>; the ViewModel puts newly opened text into it through <c>LoadedText</c>.
/// </summary>
public partial class MarkdownEditorView : UserControl
{
    private const double PeekDefaultHeight = 220;

    private MarkdownEditingViewModel? _viewModel;

    public MarkdownEditorView()
    {
        InitializeComponent();
        Editor.TextChanged += (_, _) =>
        {
            if (_viewModel is not null)
            {
                _viewModel.Text = Editor.Text ?? string.Empty;
                UpdatePeek();
            }
        };
        FullPreview.BlockClicked += (_, versionId) => _viewModel?.RequestVersion(versionId);
        FullPreview.BlockActionRequested += (_, e) => _ = HandleBlockActionAsync(e);
        Editor.TextArea.Caret.PositionChanged += (_, _) => UpdatePeek();
        Editor.TextArea.SelectionChanged += (_, _) => UpdatePeek();
        KeyDown += (_, e) => HandleKey(e);
        Editor.AddHandler(KeyDownEvent, (_, e) => HandlePasteKey(e), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => Attach();

        // Saving by itself (documents only, when the setting is on): also when the text box loses the focus or the window is left.
        Editor.LostFocus += (_, _) => _ = _viewModel?.AutoSaveNowAsync();
        AttachedToVisualTree += (_, _) =>
        {
            _window = TopLevel.GetTopLevel(this) as Window;
            if (_window is not null)
            {
                _window.Deactivated += OnWindowDeactivated;
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_window is not null)
            {
                _window.Deactivated -= OnWindowDeactivated;
                _window = null;
            }
        };
    }

    private Window? _window;

    private void OnWindowDeactivated(object? sender, EventArgs e) => _ = _viewModel?.AutoSaveNowAsync();

    /// <summary>Gives the focus to the text box.</summary>
    public void FocusEditor() => Editor.Focus();

    /// <summary>
    /// Ctrl+S saves, Ctrl+E switches between editing and the full preview, F5 opens the block preview and Escape closes it.
    /// The page that holds the editor also calls this for the keys pressed on its own buttons.
    /// </summary>
    public void HandleKey(KeyEventArgs e)
    {
        if (e.Handled || _viewModel is null)
        {
            return;
        }

        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) && _viewModel.SaveCommand.CanExecute(null))
        {
            _viewModel.SaveCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.E && e.KeyModifiers == KeyModifiers.Control)
        {
            _viewModel.TogglePreviewCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
        {
            _viewModel.TogglePeekCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _viewModel.IsPeekOpen)
        {
            _viewModel.IsPeekOpen = false;
            e.Handled = true;
        }
    }

    // An icon of the block-editing preview was clicked: edit or delete the block, or choose what to add after it.
    private async Task HandleBlockActionAsync(BlockActionEventArgs action)
    {
        if (_viewModel is null || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var seen = _viewModel.Text; // the text the block was chosen in; it may change while a dialog is open
        switch (action.Action)
        {
            case 'e' when _viewModel.GetBlockText(action.Index) is { } text:
            {
                var edited = await new BlockEditWindow(Loc.T("blockEdit.editTitle"), text).ShowDialog<string?>(owner);
                if (edited is not null && edited != text && !_viewModel.EditBlock(seen, action.Index, edited))
                {
                    await KeepTextAsync(owner, edited);
                }

                break;
            }

            case 'd':
                if (await new DialogService(() => owner).ConfirmAsync(Loc.T("blockEdit.deleteTitle"), Loc.T("blockEdit.deleteBody"))
                    && !_viewModel.DeleteBlock(seen, action.Index))
                {
                    await new DialogService(() => owner).ShowInfoAsync(Loc.T("blockEdit.movedTitle"), Loc.T("blockEdit.notDeleted"));
                }

                break;

            case 'a':
                await AddBlockAsync(owner, seen, action.Index, action.At);
                break;

            case 'p':
                // Ctrl+V on the page, without choosing a place: the clipboard text goes after the last block.
                if (owner.Clipboard is { } clipboard && await ClipboardMarkdown.ReadAsync(clipboard) is { } pasted && !string.IsNullOrWhiteSpace(pasted))
                {
                    _viewModel.AppendBlocks(pasted);
                }

                break;
        }
    }

    /// <summary>
    /// Ctrl+V (Cmd+V, Shift+Insert) in the text editor: HTML on the clipboard (a web page, Word, an AI chat) is pasted as Markdown.
    /// Ctrl+Shift+V pastes the plain text. Without HTML the clipboard text is inserted as usual.
    /// </summary>
    private void HandlePasteKey(KeyEventArgs e)
    {
        var primary = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var isPaste = (e.Key == Key.V && primary) || (e.Key == Key.Insert && shift && !primary);
        if (!isPaste || Editor.IsReadOnly)
        {
            return;
        }

        e.Handled = true;
        _ = PasteAsync(plainTextOnly: e.Key == Key.V && shift);
    }

    private async Task PasteAsync(bool plainTextOnly)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        var text = await ClipboardMarkdown.ReadAsync(clipboard, plainTextOnly);
        if (!string.IsNullOrEmpty(text))
        {
            Editor.TextArea.Selection.ReplaceSelectionWithText(text);
        }
    }

    private async Task AddBlockAsync(Window owner, string seen, int afterIndex, Avalonia.Point? at)
    {
        var chosen = new TaskCompletionSource<MarkdownBlockKind?>();
        var menu = new ContextMenu();
        foreach (var kind in MarkdownBlockTemplates.All)
        {
            var icon = new TextBlock { FontSize = 14, Text = Sniplake.Converters.IconGlyphConverter.GlyphOf(MarkdownBlockTemplates.IconName(kind)) };
            icon.Classes.Add("icon");
            var item = new MenuItem { Header = Loc.T(MarkdownBlockTemplates.LabelKey(kind)), Icon = icon };
            var picked = kind;
            item.Click += (_, _) => chosen.TrySetResult(picked);
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => Dispatcher.UIThread.Post(() => chosen.TrySetResult(null), DispatcherPriority.Background);
        if (at is { } point)
        {
            // The menu opens at the pointer: the page is a native control, so the place comes from the page's own click.
            menu.Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft;
            menu.PlacementRect = new Avalonia.Rect(point, new Avalonia.Size(1, 1));
        }

        menu.Open(FullPreview);

        if (await chosen.Task is not { } choice || _viewModel is null)
        {
            return;
        }

        var text = await new BlockEditWindow(Loc.T("blockEdit.newTitle"), MarkdownBlockTemplates.For(choice)).ShowDialog<string?>(owner);
        if (!string.IsNullOrWhiteSpace(text) && !_viewModel.InsertBlock(seen, afterIndex, text))
        {
            await KeepTextAsync(owner, text);
        }
    }

    // The block was changed or deleted while its dialog was open: what the user typed is never written over another block, but it is not lost either.
    private async Task KeepTextAsync(Window owner, string text)
    {
        var dialogs = new DialogService(() => owner);
        if (string.IsNullOrWhiteSpace(text))
        {
            await dialogs.ShowInfoAsync(Loc.T("blockEdit.movedTitle"), Loc.T("blockEdit.notDeleted"));
        }
        else if (await dialogs.ConfirmAsync(Loc.T("blockEdit.movedTitle"), Loc.T("blockEdit.movedBody")))
        {
            _viewModel?.AppendBlocks(text);
        }
    }

    private void Attach()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.GoToLineRequested -= OnGoToLine;
        }

        _viewModel = DataContext as MarkdownEditingViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.GoToLineRequested += OnGoToLine;
            Editor.Text = _viewModel.LoadedText;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MarkdownEditingViewModel.LoadedText) && _viewModel is not null)
        {
            Editor.Text = _viewModel.LoadedText;
        }
        else if (e.PropertyName == nameof(MarkdownEditingViewModel.IsPeekOpen) && _viewModel is not null)
        {
            // The block preview takes room under the editor only while it is open.
            Body.RowDefinitions[2].Height = _viewModel.IsPeekOpen ? new GridLength(PeekDefaultHeight) : new GridLength(0);
            UpdatePeek();
            Editor.Focus();
        }
        else if (e.PropertyName == nameof(MarkdownEditingViewModel.ShowEditor) && _viewModel?.ShowEditor == true)
        {
            Editor.Focus(); // back from the full preview
        }
    }

    private void UpdatePeek()
    {
        if (_viewModel is { IsPeekOpen: true })
        {
            _viewModel.UpdatePeek(Editor.SelectionLength > 0 ? Editor.SelectionStart : Editor.CaretOffset, Editor.SelectionLength);
        }
    }

    private void OnGoToLine(object? sender, int line)
    {
        if (_viewModel is { ShowPreview: true })
        {
            // The full preview shows the text instead of the editor: it scrolls to the same heading.
            var headings = OutlineParser.Parse(_viewModel.Text);
            var index = headings.ToList().FindIndex(heading => heading.Line == line);
            if (index < 0)
            {
                index = headings.Count(heading => heading.Line <= line) - 1;
            }

            if (index >= 0)
            {
                FullPreview.ScrollToHeading(index);
            }

            return;
        }

        if (Editor.Document is not { } document || line < 1 || line > document.LineCount)
        {
            return;
        }

        Editor.CaretOffset = document.GetLineByNumber(line).Offset;
        Editor.ScrollToLine(line);
        Editor.Focus();
    }
}
