using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Core.Markdown.Editing;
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
        FullPreview.BlockActionRequested += async (_, e) =>
        {
            await HandleBlockActionAsync(e);
            if (e.Action != 'p' && e.Index >= 0)
            {
                FullPreview.SelectBlock(e.Index); // the selection (and the keyboard focus) returns to where it was
            }
        };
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
            case 'e':
                await EditBlockAsync(owner, seen, action.Index);
                break;

            case 'd':
                await DeleteBlockAsync(owner, seen, action.Index);
                break;

            case 'a':
                await ShowBlockMenuAsync(owner, seen, action.Index, action.At, null, forBlock: false);
                break;

            case 'c':
                await ShowBlockMenuAsync(owner, seen, action.Index, action.At, action.Selection, forBlock: true);
                break;

            case 'n':
            {
                // The Insert key: an empty dialog; what is written goes after the block.
                var text = await new BlockEditWindow(Loc.T("blockEdit.newTitle"), string.Empty).ShowDialog<string?>(owner);
                if (!string.IsNullOrWhiteSpace(text) && !_viewModel.InsertBlock(seen, action.Index, text))
                {
                    await KeepTextAsync(owner, text);
                }

                break;
            }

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

    private async Task EditBlockAsync(Window owner, string seen, int index)
    {
        if (_viewModel?.GetBlockText(index) is not { } text)
        {
            return;
        }

        var edited = await new BlockEditWindow(Loc.T("blockEdit.editTitle"), text).ShowDialog<string?>(owner);
        if (edited is not null && edited != text && !_viewModel.EditBlock(seen, index, edited))
        {
            await KeepTextAsync(owner, edited);
        }
    }

    private async Task DeleteBlockAsync(Window owner, string seen, int index)
    {
        if (_viewModel is not null
            && await new DialogService(() => owner).ConfirmAsync(Loc.T("blockEdit.deleteTitle"), Loc.T("blockEdit.deleteBody"))
            && !_viewModel.DeleteBlock(seen, index))
        {
            await new DialogService(() => owner).ShowInfoAsync(Loc.T("blockEdit.movedTitle"), Loc.T("blockEdit.notDeleted"));
        }
    }

    private static async Task CopyTextAsync(Window owner, string text)
    {
        if (owner.Clipboard is { } clipboard)
        {
            var data = new Avalonia.Input.DataTransfer();
            data.Add(Avalonia.Input.DataTransferItem.CreateText(text));
            await clipboard.SetDataAsync(data);
        }
    }

    private enum BlockCommand
    {
        Copy,
        CopySelection,
        Edit,
        Delete,
        Paste,
        Bold,
        Italic,
        Strikethrough,
        ClearFormat,
    }

    /// <summary>
    /// The two menus of the block-editing page. The "+" line opens the one for adding after block <paramref name="index"/> (-1: at the
    /// start): a row of icon tiles for the kinds of blocks (Note to AI first) and Paste (the clipboard text as new block(s)). A right click on a block (<paramref name="forBlock"/>)
    /// opens the one for that block: a row of icon tiles that format the selected text (Bold, Italic, Strikethrough, Clear formatting), then Edit, Copy, Copy selected text and Delete.
    /// </summary>
    private async Task ShowBlockMenuAsync(Window owner, string seen, int index, Avalonia.Point? at, string? selection, bool forBlock)
    {
        var chosen = new TaskCompletionSource<object?>();
        var menu = new ContextMenu();

        void AddItem(string iconName, string header, object picked, bool enabled = true)
        {
            var icon = new TextBlock { FontSize = 14, Text = Sniplake.Converters.IconGlyphConverter.GlyphOf(iconName) };
            icon.Classes.Add("icon");
            var item = new MenuItem { Header = header, Icon = icon, IsEnabled = enabled };
            item.Click += (_, _) => chosen.TrySetResult(picked);
            menu.Items.Add(item);
        }

        // A row of icon tiles; a row of its own, never drawn as a chosen entry: the tiles in it are what is chosen.
        void AddTiles(string heading, params QuickTile[] tiles)
        {
            var row = new MenuItem { Header = new IconQuickBar(tiles, heading), Padding = new Avalonia.Thickness(0) };
            row.Classes.Add("quickBar");
            menu.Items.Add(row);
        }

        QuickTile Tile(string iconName, string label, object picked, bool enabled = true, bool highlight = false) =>
            new(iconName, label, () =>
            {
                chosen.TrySetResult(picked);
                menu.Close();
            }, enabled, highlight);

        if (forBlock)
        {
            if (_viewModel?.GetBlockText(index) is null)
            {
                return;
            }

            // The formats need the selected text to be found once in the Markdown of the block.
            var canFormat = _viewModel.CanFormatInBlock(index, selection);
            AddTiles(
                Loc.T("blockEdit.formatHeading"),
                Tile("text-bold", Loc.T("blockEdit.bold"), BlockCommand.Bold, canFormat),
                Tile("text-italic", Loc.T("blockEdit.italic"), BlockCommand.Italic, canFormat),
                Tile("text-strikethrough", Loc.T("blockEdit.strikethrough"), BlockCommand.Strikethrough, canFormat),
                Tile("text-clear-formatting", Loc.T("blockEdit.clearFormat"), BlockCommand.ClearFormat, canFormat));
            menu.Items.Add(new Separator());
            AddItem("edit", Loc.T("blockEdit.menuEdit"), BlockCommand.Edit);
            AddItem("copy", Loc.T("blockEdit.copy"), BlockCommand.Copy);
            AddItem("copy", Loc.T("blockEdit.copySelection"), BlockCommand.CopySelection, !string.IsNullOrEmpty(selection));
            AddItem("delete", Loc.T("blockEdit.menuDelete"), BlockCommand.Delete);
        }
        else
        {
            // One icon tile for each kind of block (the note to the AI first, in yellow), then Paste.
            AddTiles(
                Loc.T("blockEdit.add"),
                [.. MarkdownBlockTemplates.All.Select(kind => Tile(
                    MarkdownBlockTemplates.IconName(kind), Loc.T(MarkdownBlockTemplates.LabelKey(kind)), kind, highlight: kind == MarkdownBlockKind.NoteToAi))]);
            menu.Items.Add(new Separator());
            AddItem("clipboard-paste", Loc.T("blockEdit.paste"), BlockCommand.Paste);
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

        switch (choice)
        {
            case BlockCommand.Copy when _viewModel.GetBlockText(index) is { } blockText:
                await CopyTextAsync(owner, blockText);
                break;

            case BlockCommand.CopySelection when !string.IsNullOrEmpty(selection):
                await CopyTextAsync(owner, selection);
                break;

            case BlockCommand.Edit:
                await EditBlockAsync(owner, seen, index);
                break;

            case BlockCommand.Bold or BlockCommand.Italic or BlockCommand.Strikethrough or BlockCommand.ClearFormat when !string.IsNullOrEmpty(selection):
            {
                InlineFormat? format = (BlockCommand)choice switch
                {
                    BlockCommand.Bold => InlineFormat.Bold,
                    BlockCommand.Italic => InlineFormat.Italic,
                    BlockCommand.Strikethrough => InlineFormat.Strikethrough,
                    _ => null,
                };
                if (!_viewModel.FormatInBlock(seen, index, selection, format))
                {
                    await new DialogService(() => owner).ShowInfoAsync(Loc.T("blockEdit.movedTitle"), Loc.T("blockEdit.notFormatted"));
                }

                break;
            }

            case BlockCommand.Delete:
                await DeleteBlockAsync(owner, seen, index);
                break;

            case BlockCommand.Paste:
                if (owner.Clipboard is { } clipboard && await ClipboardMarkdown.ReadAsync(clipboard) is { } pasted
                    && !string.IsNullOrWhiteSpace(pasted) && !_viewModel.InsertBlock(seen, index, pasted))
                {
                    await KeepTextAsync(owner, pasted);
                }

                break;

            case MarkdownBlockKind kind:
            {
                var text = await new BlockEditWindow(Loc.T("blockEdit.newTitle"), MarkdownBlockTemplates.For(kind)).ShowDialog<string?>(owner);
                if (!string.IsNullOrWhiteSpace(text) && !_viewModel.InsertBlock(seen, index, text))
                {
                    await KeepTextAsync(owner, text);
                }

                break;
            }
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
