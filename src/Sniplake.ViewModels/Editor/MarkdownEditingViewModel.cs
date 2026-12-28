using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Core.Markdown.Editing;

namespace Sniplake.ViewModels.Editor;

/// <summary>
/// What every Markdown editor of the app shares: the text and whether it is saved, the editing mode and the full preview (Ctrl+E),
/// the block preview under the editor (F5), going to a line, and the Save command. The documents, the templates and the actions
/// each say what is being edited and how it is saved (<see cref="TrySaveAsync"/>); the view is one control for all of them.
/// </summary>
public abstract partial class MarkdownEditingViewModel : ObservableObject
{
    /// <summary>The text as it was last read or saved; <see cref="IsDirty"/> compares the text with it.</summary>
    protected string SavedText { get; set; } = string.Empty;

    /// <summary>The label and tip of the button for the block preview under the editor.</summary>
    public string PeekLabel { get; } = Loc.T("main.splitPreview");

    public string PeekTip { get; } = Loc.T("main.splitPreviewTip");

    /// <summary>The label of the button for the full preview, which takes the place of the editor.</summary>
    public string PreviewLabel { get; } = Loc.T("editor.preview");

    /// <summary>The label of the Save button.</summary>
    public string SaveLabel { get; } = Loc.T("editor.save");

    /// <summary>The full preview (Ctrl+E): the rendered text takes the place of the editor.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEditor), nameof(ShowPreview), nameof(ShowPeek), nameof(ShowUnsavedBanner))]
    private bool _isPreviewMode;

    partial void OnIsPreviewModeChanged(bool value)
    {
        if (!value)
        {
            IsBlockEditOn = false; // the plain editor and editing by blocks exclude each other
        }

        OnEditingStateChanged();
        NotifyAuthorshipShown();
        NotifyBlockEditShown();
    }

    /// <summary>The label of the edit on/off button (Ctrl+E): on shows the editor, off shows the preview.</summary>
    public string ModeLabel { get; } = Loc.T("common.edit");

    /// <summary>Something is open in the editor (a document, a template, an action).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEditor), nameof(ShowPreview), nameof(ShowPeek), nameof(IsDirty), nameof(ShowUnsavedBanner))]
    private bool _hasDocument;

    partial void OnHasDocumentChanged(bool value)
    {
        OnEditingStateChanged();
        OnPropertyChanged(nameof(CanShowAuthorship));
        OnPropertyChanged(nameof(CanBlockEdit));
        NotifyAuthorshipShown();
        NotifyBlockEditShown();
    }

    /// <summary>The block preview (F5) is switched on: under the editor, only the block at the caret (or the selection) is rendered.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPeek))]
    private bool _isPeekOpen;

    /// <summary>The Markdown of the block shown in the block preview; empty when there is none.</summary>
    [ObservableProperty]
    private string _peekMarkdown = string.Empty;

    /// <summary>The text in the editor; the view keeps it in step with the text box.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty), nameof(ShowUnsavedBanner))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _text = string.Empty;

    partial void OnTextChanged(string value)
    {
        OnEditingStateChanged();
        ScheduleAutoSave();
    }

    /// <summary>Set when something is opened: the view puts it into the text box (the text box is the one that changes <see cref="Text"/> afterwards).</summary>
    [ObservableProperty]
    private string _loadedText = string.Empty;

    partial void OnLoadedTextChanged(string value) => AutoSaveSuspended = false; // another text was put in: a failed save is no reason to stop any more

    // ---- Saving by itself ------------------------------------------------------------------------------------

    /// <summary>Whether the text is saved by itself (a moment after the last change, and when <see cref="AutoSaveNowAsync"/> is called). Only documents do it.</summary>
    protected virtual bool AutoSaveEnabled => false;

    /// <summary>How long the text must stay unchanged before it is saved by itself.</summary>
    public TimeSpan AutoSaveDelay { get; set; } = TimeSpan.FromSeconds(2);

    private CancellationTokenSource? _autoSave;

    // Set when a save by itself failed (e.g. the file was changed elsewhere): it is not tried again until the text is replaced or saved by hand.
    private bool _autoSaveSuspended;

    private bool AutoSaveSuspended
    {
        get => _autoSaveSuspended;
        set
        {
            if (_autoSaveSuspended != value)
            {
                _autoSaveSuspended = value;
                OnPropertyChanged(nameof(ShowUnsavedBanner));
            }
        }
    }

    private void ScheduleAutoSave()
    {
        CancelAutoSave();
        if (!AutoSaveEnabled || AutoSaveSuspended || !IsDirty)
        {
            return;
        }

        var source = _autoSave = new CancellationTokenSource();
        _ = AutoSaveAfterDelayAsync(source.Token);
    }

    private void CancelAutoSave()
    {
        _autoSave?.Cancel();
        _autoSave?.Dispose();
        _autoSave = null;
    }

    private async Task AutoSaveAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(AutoSaveDelay, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await AutoSaveNowAsync();
    }

    /// <summary>Saves the changed text now when saving by itself is on (the editor lost the focus); does nothing otherwise.</summary>
    public async Task AutoSaveNowAsync()
    {
        CancelAutoSave();
        if (!AutoSaveEnabled || AutoSaveSuspended || !IsDirty)
        {
            return;
        }

        if (!await TrySaveAsync())
        {
            AutoSaveSuspended = true;
        }
    }

    public bool ShowEditor => HasDocument && !IsPreviewMode;

    public bool ShowPreview => HasDocument && IsPreviewMode;

    /// <summary>The block preview is shown only under the editor; in the full preview it goes away and returns with the editor.</summary>
    public bool ShowPeek => ShowEditor && IsPeekOpen;

    public bool IsDirty => HasDocument && !string.Equals(Text, SavedText, StringComparison.Ordinal);

    /// <summary>
    /// The info bar over the editor: the text was changed and not saved yet (while editing, in the editor or by blocks; not in the plain preview).
    /// Where the text is saved by itself it appears only when that failed.
    /// </summary>
    public bool ShowUnsavedBanner => IsDirty && (ShowEditor || ShowBlockEdit) && (!AutoSaveEnabled || AutoSaveSuspended);

    public string CancelLabel { get; } = Loc.T("common.cancel");

    /// <summary>Throws the unsaved changes away: the saved text comes back.</summary>
    [RelayCommand]
    private void DiscardChanges() => ReplaceText(SavedText);

    public string UnsavedBannerText { get; } = Loc.T("editor.unsavedBanner");

    /// <summary>Called when the mode, the text or whether something is open changed, for what a subclass shows from them.</summary>
    protected virtual void OnEditingStateChanged()
    {
    }

    [RelayCommand]
    private void TogglePreview() => IsPreviewMode = !IsPreviewMode;

    // ---- Who wrote what: the preview with a coloured edge on every block ------------------------------------

    /// <summary>The label and tip of the toolbar button that shows the authors of the blocks.</summary>
    public string AuthorshipLabel { get; } = Loc.T("authorship.toggle");

    public string AuthorshipTip { get; } = Loc.T("authorship.toggleTip");

    /// <summary>The authorship view is switched on; it shows in the full preview (switching it on goes there).</summary>
    [ObservableProperty]
    private bool _isAuthorshipOn;

    partial void OnIsAuthorshipOnChanged(bool value)
    {
        OnEditingStateChanged();
        NotifyAuthorshipShown();
        NotifyBlockEditShown();
    }

    /// <summary>The editor can tell the authors of its blocks (only the documents of a project have versions).</summary>
    public virtual bool CanShowAuthorship => false;

    /// <summary>The preview shows who wrote what.</summary>
    public bool ShowAuthorship => CanShowAuthorship && IsAuthorshipOn && ShowPreview;

    /// <summary>The legend is shown above the text while there is an author to list.</summary>
    public bool ShowAuthorshipLegend => ShowAuthorship && AuthorshipLegend.Count > 0;

    /// <summary>The reason there is nothing to show (history off, no versions), shown instead of the legend.</summary>
    public bool ShowAuthorshipNote => ShowAuthorship && AuthorshipNote.Length > 0;

    /// <summary>The marks of the blocks of <see cref="Text"/>; null while the authors are not shown.</summary>
    [ObservableProperty]
    private IReadOnlyList<BlockMark>? _blockMarks;

    /// <summary>The authors whose blocks the legend switched off (<see cref="AuthorLegendItem.Key"/>).</summary>
    [ObservableProperty]
    private IReadOnlyCollection<string> _hiddenAuthors = [];

    public ObservableCollection<AuthorLegendItem> AuthorshipLegend { get; } = [];

    private IReadOnlyList<GhostMark> _deletedBlocks = [];

    /// <summary>The deleted blocks are shown among the others (struck through, where they used to be).</summary>
    [ObservableProperty]
    private bool _showDeleted;

    partial void OnShowDeletedChanged(bool value)
    {
        ShownGhosts = value ? _deletedBlocks : null;
        OnPropertyChanged(nameof(DeletedOpacity));
    }

    /// <summary>The switch is faded while the deleted blocks are not shown, like an author that is switched off.</summary>
    public double DeletedOpacity => ShowDeleted ? 1 : 0.4;

    [RelayCommand]
    private void ToggleDeleted() => ShowDeleted = !ShowDeleted;

    /// <summary>What the preview puts in as deleted blocks: the deleted ones while they are switched on, otherwise nothing.</summary>
    [ObservableProperty]
    private IReadOnlyList<GhostMark>? _shownGhosts;

    /// <summary>There are deleted blocks to show.</summary>
    public bool HasDeletedBlocks => _deletedBlocks.Count > 0;

    /// <summary>The label of the switch for the deleted blocks, with their number.</summary>
    public string DeletedLabel => Loc.F("authorship.showDeleted", _deletedBlocks.Count);

    /// <summary>Takes the deleted blocks of the document being shown (they are put into the page while <see cref="ShowDeleted"/> is on).</summary>
    protected void SetDeletedBlocks(IReadOnlyList<GhostMark> blocks)
    {
        _deletedBlocks = blocks;
        ShownGhosts = ShowDeleted ? blocks : null;
        OnPropertyChanged(nameof(HasDeletedBlocks));
        OnPropertyChanged(nameof(DeletedLabel));
    }

    [ObservableProperty]
    private string _authorshipNote = string.Empty;

    partial void OnAuthorshipNoteChanged(string value) => NotifyAuthorshipShown();

    /// <summary>Tells the view what of the authorship view is shown (the mode, the document, the legend or the note changed).</summary>
    protected void NotifyAuthorshipShown()
    {
        OnPropertyChanged(nameof(ShowAuthorship));
        OnPropertyChanged(nameof(ShowAuthorshipLegend));
        OnPropertyChanged(nameof(ShowAuthorshipNote));
        OnPropertyChanged(nameof(ShowUnsavedBanner));
    }

    [RelayCommand]
    private void ToggleAuthorship()
    {
        if (!CanShowAuthorship)
        {
            return;
        }

        if (!IsAuthorshipOn)
        {
            // Remember the mode the editor was in, to go back to it when the view is switched off.
            _modeBeforeAuthorship = (IsPreviewMode, IsBlockEditOn);
            IsAuthorshipOn = true;
            IsBlockEditOn = false; // both put their marks on the same blocks
            IsPreviewMode = true; // the authors are shown on the rendered text
            return;
        }

        IsAuthorshipOn = false;
        if (_modeBeforeAuthorship is var (wasPreview, wasBlockEdit) && IsPreviewMode)
        {
            _modeBeforeAuthorship = null;
            IsPreviewMode = wasPreview;
            IsBlockEditOn = wasPreview && wasBlockEdit; // leaving the preview switches block editing off
        }
    }

    private (bool Preview, bool BlockEdit)? _modeBeforeAuthorship;

    // ---- Editing the rendered text block by block ------------------------------------------------------------

    /// <summary>The label and tip of the toolbar button that switches editing by blocks on.</summary>
    public string BlockEditLabel { get; } = Loc.T("blockEdit.toggle");

    public string BlockEditTip { get; } = Loc.T("blockEdit.toggleTip");

    /// <summary>Editing by blocks is switched on; it works in the full preview (switching it on goes there).</summary>
    [ObservableProperty]
    private bool _isBlockEditOn;

    partial void OnIsBlockEditOnChanged(bool value) => NotifyBlockEditShown();

    /// <summary>The preview lets its blocks be edited (it is the full preview and the authors are not shown).</summary>
    public bool ShowBlockEdit => CanBlockEdit && IsBlockEditOn && ShowPreview && !IsAuthorshipOn;

    /// <summary>Editing by blocks is offered (documents only; not for templates and actions).</summary>
    public virtual bool CanBlockEdit => false;

    private static readonly BlockEditLabels BlockLabels = new(Loc.T("blockEdit.edit"), Loc.T("blockEdit.delete"), Loc.T("blockEdit.add"));

    /// <summary>The tooltips of the icons the preview puts beside its blocks; null while editing by blocks is off.</summary>
    public BlockEditLabels? BlockEditLabels => ShowBlockEdit ? BlockLabels : null;

    private void NotifyBlockEditShown()
    {
        OnPropertyChanged(nameof(ShowBlockEdit));
        OnPropertyChanged(nameof(BlockEditLabels));
        OnPropertyChanged(nameof(ShowUnsavedBanner));
    }

    [RelayCommand]
    private void ToggleBlockEdit()
    {
        IsBlockEditOn = !IsBlockEditOn;
        if (IsBlockEditOn)
        {
            IsAuthorshipOn = false; // both put their marks on the same blocks
            _modeBeforeAuthorship = null; // the user chose a mode of their own
            IsPreviewMode = true;
        }
    }

    /// <summary>The Markdown of block <paramref name="index"/> (a piece in the sense of <see cref="MarkdownBlockSplitter"/>); null if there is none.</summary>
    public string? GetBlockText(int index) => MarkdownBlockEditor.GetText(Text, index);

    // The text can change while a dialog about a block is open (an AI tool wrote in the document and it was read again), so the block is
    // looked up again: the number alone would then point to another block.

    /// <summary>
    /// Writes block <paramref name="index"/> of <paramref name="seen"/> (the text when the block was chosen) as <paramref name="markdown"/>
    /// (empty text deletes it); the change is not saved yet. False, and nothing changes, when that block is not there any more.
    /// </summary>
    public bool EditBlock(string seen, int index, string markdown) =>
        MarkdownBlockEditor.Locate(seen, index, Text) is { } now && Apply(MarkdownBlockEditor.Replace(Text, now, markdown));

    /// <summary>
    /// Puts <paramref name="format"/> on the text <paramref name="selection"/> (selected in the preview) in block <paramref name="index"/> of
    /// <paramref name="seen"/>, or takes it off when it already has it; a null <paramref name="format"/> takes bold, italic and strikethrough
    /// off. The change is not saved yet. False, and nothing changes, when the block or the selected text cannot be found for certain.
    /// </summary>
    public bool FormatInBlock(string seen, int index, string selection, InlineFormat? format)
    {
        if (MarkdownBlockEditor.Locate(seen, index, Text) is not { } now || MarkdownBlockEditor.GetText(Text, now) is not { } block)
        {
            return false;
        }

        var changed = format is { } f ? MarkdownInlineFormatting.Toggle(block, selection, f) : MarkdownInlineFormatting.Clear(block, selection);
        return changed is not null && changed != block && Apply(MarkdownBlockEditor.Replace(Text, now, changed));
    }

    /// <summary>True when a format can be put on <paramref name="selection"/> in block <paramref name="index"/> (the text is found there exactly once).</summary>
    public bool CanFormatInBlock(int index, string? selection) =>
        !string.IsNullOrWhiteSpace(selection) && GetBlockText(index) is { } block && MarkdownInlineFormatting.CanFormat(block, selection);

    /// <summary>Deletes block <paramref name="index"/> of <paramref name="seen"/>; the change is not saved yet. False when that block is not there any more.</summary>
    public bool DeleteBlock(string seen, int index) =>
        MarkdownBlockEditor.Locate(seen, index, Text) is { } now && Apply(MarkdownBlockEditor.Delete(Text, now));

    /// <summary>
    /// Writes a new block after block <paramref name="afterIndex"/> of <paramref name="seen"/> (-1: at the start); the change is not saved yet.
    /// False when that block is not there any more.
    /// </summary>
    public bool InsertBlock(string seen, int afterIndex, string markdown) =>
        (afterIndex < 0 ? afterIndex : MarkdownBlockEditor.Locate(seen, afterIndex, Text)) is { } now
        && Apply(MarkdownBlockEditor.Insert(Text, now, markdown));

    /// <summary>Writes <paramref name="markdown"/> after the last block (it fills an empty document); the change is not saved yet.</summary>
    public bool AppendBlocks(string markdown) => Apply(MarkdownBlockEditor.Append(Text, markdown));

    private bool Apply(string? changed)
    {
        if (changed is null || !HasDocument)
        {
            return false;
        }

        ReplaceText(changed);
        return true;
    }

    /// <summary>Dims or restores the blocks of an author (a click on their row in the legend).</summary>
    [RelayCommand]
    private void ToggleAuthor(AuthorLegendItem? author)
    {
        if (author is null)
        {
            return;
        }

        author.IsHidden = !author.IsHidden;
        HiddenAuthors = AuthorshipLegend.Where(item => item.IsHidden).Select(item => item.Key).ToList();
    }

    /// <summary>Raised when a block was clicked: the version that wrote it should be shown in the history.</summary>
    public event EventHandler<string>? VersionRequested;

    public void RequestVersion(string versionId) => VersionRequested?.Invoke(this, versionId);

    [RelayCommand]
    private void TogglePeek()
    {
        if (ShowEditor)
        {
            IsPeekOpen = !IsPeekOpen;
        }
    }

    /// <summary>Called by the view when the caret, the selection or the text changes: the block preview follows (the selection wins over the block at the caret).</summary>
    public void UpdatePeek(int caret, int selectionLength) =>
        PeekMarkdown = IsPeekOpen ? MarkdownBlockLocator.Find(Text, caret, selectionLength) ?? string.Empty : string.Empty;

    /// <summary>Raised when the view should put the cursor on a line (1-based), e.g. a heading chosen in the outline.</summary>
    public event EventHandler<int>? GoToLineRequested;

    public void GoToLine(int line) => GoToLineRequested?.Invoke(this, line);

    /// <summary>
    /// Puts text (a restored version) into the editor as an unsaved change: nothing is written until the person saves.
    /// Does nothing while nothing is open.
    /// </summary>
    public void ReplaceText(string text)
    {
        if (!HasDocument)
        {
            return;
        }

        if (string.Equals(LoadedText, text, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(LoadedText)); // the box may hold other text than LoadedText; make the view set it again
        }

        LoadedText = text;
        Text = text;
    }

    private bool CanSave() => IsDirty;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        CancelAutoSave();
        if (await TrySaveAsync())
        {
            AutoSaveSuspended = false;
        }
    }

    /// <summary>Saves the text; false (with a message) when it could not be saved.</summary>
    public abstract Task<bool> TrySaveAsync();
}
