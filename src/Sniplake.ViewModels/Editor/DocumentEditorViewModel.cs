using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Search;

namespace Sniplake.ViewModels.Editor;

/// <summary>
/// One choice of the status box and of the status badges in the context menu: a status the project uses, with its icon and the flags
/// the views style its colour by. <see cref="IsCurrent"/> marks the status the open document has.
/// </summary>
public sealed partial class StatusOption : ObservableObject
{
    public StatusOption(DocumentStatus status, string key, string label, string hint)
    {
        Status = status;
        Key = key;
        Label = label;
        Hint = hint;
    }

    public DocumentStatus Status { get; }

    public string Key { get; }

    public string Label { get; }

    public string Hint { get; }

    /// <summary>The icon of the badge, like in the Windows app.</summary>
    public string Icon => Status switch
    {
        DocumentStatus.Editing => "edit",
        DocumentStatus.Done => "checkmark",
        DocumentStatus.Out => "arrow-up-right",
        DocumentStatus.Obsolete => "archive",
        _ => "lightbulb",
    };

    public bool IsDraft => Status == DocumentStatus.Draft;

    public bool IsEditing => Status == DocumentStatus.Editing;

    public bool IsDone => Status == DocumentStatus.Done;

    public bool IsOut => Status == DocumentStatus.Out;

    public bool IsObsolete => Status == DocumentStatus.Obsolete;

    [ObservableProperty]
    private bool _isCurrent;
}

/// <summary>One choice of the type box: a type the project uses (null: the document has none), with its icon and colour.</summary>
public sealed record KindOption(DocumentKind? Kind, string Label, string Icon, string Color);

/// <summary>
/// The editing of one document: opens it, keeps its text and saves it on request (and before another document is opened).
/// A file changed outside Sniplake is never overwritten: the save fails with a message and the text stays in the editor.
/// The main window has one of these that follows the list; every editor window has its own.
/// </summary>
public sealed partial class DocumentEditorViewModel : MarkdownEditingViewModel, IDisposable
{
    private readonly WorkspaceContext _workspace;
    private IDocumentRepository? _repository;
    private Document? _document;
    private int _version;

    private readonly IDialogService? _dialogs;
    private readonly HandOffSuggestions _suggestions = new();
    private readonly DocumentExporter _exporter = new();

    public DocumentEditorViewModel(WorkspaceContext workspace, IDialogService? dialogs = null)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _message = Loc.T("editor.selectDocument");
        _workspace.DocumentSaved += OnDocumentSaved;
        _workspace.ExternalChange += OnExternalChange;
    }

    public void Dispose()
    {
        _workspace.DocumentSaved -= OnDocumentSaved;
        _workspace.ExternalChange -= OnExternalChange;
    }

    /// <summary>
    /// Another program changed files: when the open document differs from what is on disk now (our own saves show up here too and
    /// are skipped), it is read again; unsaved text of this editor is never replaced.
    /// </summary>
    private async void OnExternalChange(object? sender, ExternalChangeEventArgs e)
    {
        if (IsDirty || !HasDocument || _document?.RelativePath is not { } path || !e.Affects(path)
            || _workspace.Current is not { } session)
        {
            return;
        }

        try
        {
            var onDisk = await session.ProjectDocuments.LoadAsync(path);
            if (onDisk is null || IsDirty || !string.Equals(_document?.RelativePath, path, StringComparison.OrdinalIgnoreCase)
                || onDisk.FileLastWriteUtc == _document.FileLastWriteUtc && onDisk.Content == _document.Content)
            {
                return;
            }

            await OpenPathAsync(path, reload: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentFormatException)
        {
            // the file is being written or gone: the next change event tries again
        }
    }

    /// <summary>The same document was saved in another editor (e.g. an editor window): this one reads it again, unless it has unsaved text of its own.</summary>
    private void OnDocumentSaved(object? sender, DocumentSavedEventArgs e)
    {
        if (ReferenceEquals(e.Source, this) || IsDirty || !HasDocument
            || !string.Equals(_document?.RelativePath, e.Path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _ = OpenPathAsync(e.Path, reload: true);
    }

    /// <summary>What the document shows besides the common state: the tags, the hand-off row, the state of the text and the message.</summary>
    protected override void OnEditingStateChanged()
    {
        OnPropertyChanged(nameof(ShowTags));
        OnPropertyChanged(nameof(ShowOutRow));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ShowsProblem));
        OnPropertyChanged(nameof(ShowsDeleted));
        OnPropertyChanged(nameof(ShowsEmptyMessage));
        _ = RefreshAuthorshipAsync(); // the text, the mode or the document changed: the authors are worked out again while they are shown
    }

    /// <summary>The blocks of a project document have authors (its versions tell them).</summary>
    public override bool CanShowAuthorship => HasDocument;

    public override bool CanBlockEdit => HasDocument;

    private int _authorshipRefresh;

    /// <summary>
    /// Works out who wrote each block of the text in the editor (from the saved versions; text that is not saved yet is marked as such)
    /// and gives the preview the marks and the legend. Does nothing while the authors are not shown.
    /// </summary>
    private async Task RefreshAuthorshipAsync()
    {
        var token = ++_authorshipRefresh;
        if (!ShowAuthorship)
        {
            ShowAuthorshipResult(null, string.Empty);
            return;
        }

        if (_document is not { } document || _workspace.Current is not { } session || DocumentId.Get(document) is not { } id
            || document.RelativePath is not { } path || session.History.ProjectFolderOf(path) is not { } folder)
        {
            ShowAuthorshipResult(null, Loc.T("authorship.notProject"));
            return;
        }

        var text = Text;
        try
        {
            if (!await session.History.IsEnabledAsync(path))
            {
                ShowAuthorshipResult(null, Loc.T("authorship.historyOff"), token);
                return;
            }

            var saved = await session.Authorship.ReadAsync(folder, id, document.Created);
            if (saved is null)
            {
                ShowAuthorshipResult(null, Loc.T("authorship.noVersions"), token);
                return;
            }

            // The text in the editor against the newest version: what is not in it yet belongs to nobody saved.
            var owner = new AuthorshipOwner(AuthorshipSource.Unsaved, string.Empty, null, null);
            var blocks = BlockAuthorshipCalculator.Apply(saved, text, owner);
            ShowAuthorshipResult(AuthorshipPresenter.Present(blocks, HiddenAuthors), string.Empty, token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentFormatException)
        {
            ShowAuthorshipResult(null, Loc.T("authorship.noVersions"), token);
        }
    }

    private void ShowAuthorshipResult(AuthorshipPresentation? presentation, string note, int? token = null)
    {
        if (token is { } t && t != _authorshipRefresh)
        {
            return; // a newer refresh has started
        }

        if (presentation is null && BlockMarks is null && AuthorshipLegend.Count == 0 && AuthorshipNote == note)
        {
            return;
        }

        AuthorshipLegend.Clear();
        foreach (var item in presentation?.Legend ?? [])
        {
            AuthorshipLegend.Add(item);
        }

        SetDeletedBlocks(presentation?.Ghosts ?? []);
        BlockMarks = presentation?.Marks;
        AuthorshipNote = note;
        NotifyAuthorshipShown();
    }

    private IFileLauncher? _launcher;

    /// <summary>Opens where an out document went (a link, a folder, a file); null where nothing can be opened (the link is then plain text).</summary>
    public IFileLauncher? Launcher
    {
        get => _launcher;
        set
        {
            _launcher = value;
            OnPropertyChanged(nameof(CanOpenOutTo));
            OpenOutToCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>The actions of the main window for the open document (open in a window, rename, move, delete); null where there are none (an editor window).</summary>
    public Actions.ContentCommands? Commands { get; set; }

    public string OpenInWindowLabel { get; } = Loc.T("menu.openInWindow");

    public string RenameLabel { get; } = Loc.T("common.rename");

    public string MoveLabel { get; } = Loc.T("menu.moveTo");

    public string DeleteLabel { get; } = Loc.T("common.delete");

    public string MoreLabel { get; } = Loc.T("common.moreActions");

    public string StatusFieldLabel { get; } = Loc.T("status.field");

    public string KindFieldLabel { get; } = Loc.T("kind.field");

    /// <summary>The statuses the document's project uses, in their natural order.</summary>
    public ObservableCollection<StatusOption> StatusOptions { get; } = [];

    /// <summary>The types the document's project uses (and the one the document has, even when the project turned it off).</summary>
    public ObservableCollection<KindOption> KindOptions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOut), nameof(ShowOutRow))]
    [NotifyCanExecuteChangedFor(nameof(EditHandOffCommand))]
    private StatusOption? _selectedStatus;

    [ObservableProperty]
    private KindOption? _selectedKind;

    /// <summary>The open document is flagged (the flag of the list).</summary>
    [ObservableProperty]
    private bool _isFlagged;

    /// <summary>The open document has the tag the AI tools use for what they may edit (the AI tag of the settings).</summary>
    [ObservableProperty]
    private bool _hasAiTag;

    public string FlagLabel { get; } = Loc.T("menu.flagSwitch");

    public string FlagTip { get; } = Loc.T("menu.flagToggle");

    public string AiTagLabel { get; } = Loc.T("menu.mcpTag");

    /// <summary>The tag of the settings, or null when it is not usable.</summary>
    private string? AiTag => McpSettingsRules.DocumentTag;

    /// <summary>Whether the document can be tagged: there is a tag to use.</summary>
    public bool CanToggleAiTag => HasDocument && AiTag is not null;

    [RelayCommand]
    private Task ToggleFlag() => ChangeHeaderAsync(document => document.Flagged = !document.Flagged);

    [RelayCommand(CanExecute = nameof(CanToggleAiTag))]
    private Task ToggleAiTag()
    {
        var tag = AiTag!;
        return ChangeHeaderAsync(document =>
        {
            var had = document.Tags.Any(t => string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase));
            document.Tags.RemoveAll(t => string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase));
            if (!had)
            {
                document.Tags.Add(tag);
            }
        });
    }

    /// <summary>The line under the toolbar of an out document: what it went for and where (a link when that can be opened), and whether it is expected back.</summary>
    public bool ShowOutRow => HasDocument && IsOut;

    /// <summary>What an out document went for ("Out for Review", or just "Out"); the line starts with it.</summary>
    [ObservableProperty]
    private string _outLead = string.Empty;

    /// <summary>Where an out document went (free text; a link while <see cref="CanOpenOutTo"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutSeparator), nameof(HasOutTo))]
    private string _outTo = string.Empty;

    /// <summary>The out document is expected back.</summary>
    [ObservableProperty]
    private bool _outReturn;

    public bool HasOutTo => OutTo.Length > 0;

    /// <summary>" · " between <see cref="OutLead"/> and the place, when there is a place.</summary>
    public string OutSeparator => HasOutTo ? " · " : string.Empty;

    public string OutReturnTip { get; } = Loc.T("status.out.returnTip");

    private OutToTarget? _outToTarget;

    /// <summary>The place can be opened: a web address, or an existing folder or file.</summary>
    public bool CanOpenOutTo => _launcher is not null && _outToTarget is not null;

    /// <summary>Opens where the out document went: the address in the browser, the folder in the file manager, the file selected in it.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenOutTo))]
    private void OpenOutTo()
    {
        if (_launcher is not { } launcher || _outToTarget is not { } target)
        {
            return;
        }

        _ = target.Kind switch
        {
            OutToKind.Web => launcher.OpenUri(target.Value),
            OutToKind.Folder => launcher.Open(target.Value),
            _ => launcher.Reveal(target.Value),
        };
    }

    private void ShowHandOff(Document? document)
    {
        var handOff = document is not null && DocumentStatusField.Get(document) == DocumentStatus.Out ? DocumentStatusField.GetHandOff(document) : null;
        OutTo = handOff?.To ?? string.Empty;
        OutReturn = handOff?.ExpectReturn == true;
        OutLead = handOff is null
            ? string.Empty
            : handOff.For is { Length: > 0 } purpose ? Loc.F("status.out.forFormat", purpose) : DocumentStatusField.Label(DocumentStatus.Out);
        _outToTarget = OutToTarget.Resolve(OutTo);
        OnPropertyChanged(nameof(CanOpenOutTo));
        OpenOutToCommand.NotifyCanExecuteChanged();
    }

    // ---- The tag selector of the toolbar ----------------------------------------------------------------

    public string TagsLabel { get; } = Loc.T("main.tags");

    public string AddTagLabel { get; } = Loc.T("main.addTag");

    public string AddTagTip { get; } = Loc.T("main.addTagTip");

    /// <summary>The tags in use in the project's documents (and those of this document), each ticked when the document has it.</summary>
    public ObservableCollection<TagChoice> TagChoices { get; } = [];

    /// <summary>The new tag typed into the selector.</summary>
    [ObservableProperty]
    private string _newTagText = string.Empty;

    /// <summary>Reads the tags in use again (the selector asks when it opens) and ticks the ones of the open document.</summary>
    public void RefreshTagChoices()
    {
        var names = new List<string>(_workspace.Current?.Index is { } index ? new AdvancedSearchService(index).GetTags() : []);
        var own = _document?.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
        foreach (var tag in own.Where(tag => !names.Contains(tag, StringComparer.CurrentCultureIgnoreCase)))
        {
            names.Add(tag);
        }

        TagChoices.Clear();
        var aiTag = AiTag;
        foreach (var name in names
                     .OrderBy(n => aiTag is null || !string.Equals(n, aiTag, StringComparison.CurrentCultureIgnoreCase)) // the reserved tag first
                     .ThenBy(n => n, StringComparer.CurrentCultureIgnoreCase))
        {
            TagChoices.Add(new TagChoice(name, own.Any(t => string.Equals(t, name, StringComparison.CurrentCultureIgnoreCase))));
        }
    }

    /// <summary>Puts the tag on the open document, or takes it off when it has it.</summary>
    [RelayCommand]
    private async Task ToggleTag(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        await ChangeHeaderAsync(document =>
        {
            if (document.Tags.RemoveAll(t => string.Equals(t, name, StringComparison.CurrentCultureIgnoreCase)) == 0)
            {
                document.Tags.Add(name);
            }
        });
        RefreshTagChoices();
    }

    /// <summary>Adds the tag typed into the selector (a tag that is not usable, e.g. with a comma, stays in the box).</summary>
    [RelayCommand]
    private async Task AddTag()
    {
        var tag = NewTagText.Trim();
        if (tag.Length == 0 || !McpSettingsRules.IsValidTag(tag))
        {
            return;
        }

        var added = await ChangeHeaderAsync(document =>
        {
            if (!document.Tags.Any(t => string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase)))
            {
                document.Tags.Add(tag);
            }
        });
        if (added)
        {
            NewTagText = string.Empty;
        }

        RefreshTagChoices();
    }

    /// <summary>The tags of the open document, shown as pills above the text while it is read (the AI tag is marked).</summary>
    public ObservableCollection<EditorTagItem> TagItems { get; } = [];

    /// <summary>The preview shows the tags of the document, when it has any.</summary>
    public bool ShowTags => ShowPreview && TagItems.Count > 0;

    private void ShowTagItems(Document? document)
    {
        var aiTag = AiTag;
        TagItems.Clear();
        foreach (var tag in (document?.Tags.Where(t => !string.IsNullOrWhiteSpace(t)) ?? [])
                     .OrderBy(t => aiTag is null || !string.Equals(t, aiTag, StringComparison.CurrentCultureIgnoreCase))) // the reserved tag first, the rest as in the document
        {
            TagItems.Add(new EditorTagItem(tag, aiTag is not null && string.Equals(tag, aiTag, StringComparison.CurrentCultureIgnoreCase)));
        }

        OnPropertyChanged(nameof(ShowTags));
    }

    /// <summary>Takes the flag and the AI tag from the document (they are in the header, so they follow what was saved).</summary>
    private void ShowMarks(Document? document)
    {
        ShowHandOff(document);
        ShowTagItems(document);
        IsFlagged = document?.Flagged ?? false;
        var tag = AiTag;
        HasAiTag = document is not null && tag is not null
            && document.Tags.Any(t => string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase));
        OnPropertyChanged(nameof(CanToggleAiTag));
        ToggleAiTagCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Raised after the status or the type of the open document was saved (the list shows it).</summary>
    public event EventHandler? HeaderChanged;

    private bool _applying;

    partial void OnSelectedStatusChanged(StatusOption? value)
    {
        foreach (var option in StatusOptions)
        {
            option.IsCurrent = ReferenceEquals(option, value);
        }

        if (_applying || value is null)
        {
            return;
        }

        if (value.Status == DocumentStatus.Out && _dialogs is not null)
        {
            _ = HandOffAsync(); // Out asks why, where to and whether it comes back
        }
        else
        {
            _ = ChangeHeaderAsync(document => DocumentStatusField.Set(document, value.Status));
        }
    }

    /// <summary>Whether the open document is out: its hand-off can then be edited.</summary>
    public bool IsOut => SelectedStatus?.Status == DocumentStatus.Out;

    public string EditHandOffLabel { get; } = Loc.T("handOff.edit");

    /// <summary>The entry of the toolbar menu that opens the hand-off of an out document.</summary>
    public string HandOffMenuLabel { get; } = Loc.T("handOff.menu");

    /// <summary>A short message about an export that went well; it takes the place of the state of the text until the text changes or another document opens.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string _notice = string.Empty;

    [RelayCommand(CanExecute = nameof(IsOut))]
    private Task EditHandOff() => HandOffAsync();

    /// <summary>
    /// Asks for the hand-off (the fields start with the current one of a document that is already out) and saves the document as
    /// out; with the export chosen the saved text is also written as a file. Cancelling leaves the document as it was.
    /// </summary>
    private async Task HandOffAsync()
    {
        if (_document is not { } document || _dialogs is null)
        {
            return;
        }

        var project = ProjectStatuses.ProjectOf(document.FolderPath) ?? string.Empty;
        if (_workspace.Current is { } session)
        {
            _suggestions.Use(session.Paths.Root);
        }

        // What the person used before comes first, then the fixed purposes that were not used yet.
        string[] fixedPurposes = [Loc.T("handOff.purpose.review"), Loc.T("handOff.purpose.development"), Loc.T("handOff.purpose.documentation")];
        var used = _suggestions.Purposes(project);
        var purposes = used.Concat(fixedPurposes.Where(p => !used.Contains(p, StringComparer.CurrentCultureIgnoreCase)));

        var dialog = new HandOffViewModel(DocumentStatusField.GetHandOff(document), purposes, _suggestions.Places(), _dialogs);
        if (await _dialogs.AskHandOffAsync(dialog) is not { } answer)
        {
            ShowOptions(document, _options); // cancelled: the box goes back to the status the document has
            return;
        }

        _suggestions.Record(project, answer.HandOff); // remembered only when the person confirmed
        if (!await ChangeHeaderAsync(d => DocumentStatusField.Set(d, DocumentStatus.Out, answer.HandOff)))
        {
            return;
        }

        if (answer.Export is { } target)
        {
            try
            {
                var path = await _exporter.ExportAsync(document.Title, SavedText, target);
                Notice = Loc.F("handOff.exported", Path.GetFileName(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Message = Loc.F("handOff.exportFailed", document.Title);
            }
        }
    }

    partial void OnSelectedKindChanged(KindOption? value)
    {
        if (!_applying && value is not null)
        {
            _ = ChangeHeaderAsync(document =>
            {
                if (value.Kind is { } kind)
                {
                    DocumentKindField.Set(document, kind);
                }
                else
                {
                    DocumentKindField.Clear(document);
                }
            });
        }
    }

    /// <summary>
    /// Changes the header of the open document (status, type) and saves it. The text in the editor is not saved with it: what is
    /// written is the text that was saved last, and the unsaved text stays in the editor.
    /// </summary>
    private async Task<bool> ChangeHeaderAsync(Action<Document> change)
    {
        // One change at a time: two quick clicks (the flag, then the tag) must not write over each other.
        await _headerGate.WaitAsync();
        try
        {
            return await ChangeHeaderCoreAsync(change);
        }
        finally
        {
            _headerGate.Release();
        }
    }

    private readonly SemaphoreSlim _headerGate = new(1, 1);

    private async Task<bool> ChangeHeaderCoreAsync(Action<Document> change)
    {
        if (_document is not { } document || _repository is not { } repository)
        {
            return false;
        }

        var content = document.Content;
        var status = DocumentStatusField.Get(document);
        var kind = DocumentKindField.Get(document);
        var flagged = document.Flagged;
        var tags = document.Tags.ToList();
        try
        {
            document.Content = SavedText;
            change(document);
            await repository.SaveAsync(document);
            Message = string.Empty;
            ShowMarks(document);
            OnPropertyChanged(nameof(OpenedDocument));
            HeaderChanged?.Invoke(this, EventArgs.Empty);
            _workspace.NotifyDocumentsChanged(); // also when this is an editor window: the list of the main window follows
            if (document.RelativePath is { } changedPath)
            {
                _workspace.NotifyDocumentSaved(this, changedPath); // and the other editors of this document
            }
            OnPropertyChanged(nameof(IsOut));
            OnPropertyChanged(nameof(ShowOutRow));
            EditHandOffCommand.NotifyCanExecuteChanged();
            return true;
        }
        catch (Exception ex) when (ex is DocumentConflictException or IOException or UnauthorizedAccessException)
        {
            // Not saved: the document and the boxes go back to what the file has.
            document.Flagged = flagged;
            document.Tags.Clear();
            document.Tags.AddRange(tags);
            DocumentStatusField.Set(document, status);
            if (kind is { } oldKind)
            {
                DocumentKindField.Set(document, oldKind);
            }
            else
            {
                DocumentKindField.Clear(document);
            }

            Message = ex is DocumentConflictException ? Loc.T("editor.conflict") : Loc.F("editor.saveFailed", ex.Message);
            ShowOptions(document, _options);
            ShowMarks(document);
            return false;
        }
        finally
        {
            document.Content = content;
        }
    }

    private ProjectInfo? _options;

    /// <summary>Fills the status and type boxes for a document from the settings of its project.</summary>
    private void ShowOptions(Document document, ProjectInfo? info)
    {
        _options = info;
        _applying = true;
        try
        {
            StatusOptions.Clear();
            foreach (var status in ProjectStatuses.EnabledOf(info))
            {
                StatusOptions.Add(new StatusOption(status, DocumentStatusField.Key(status), DocumentStatusField.Label(status),
                    Loc.T($"status.{DocumentStatusField.Key(status)}.short")));
            }

            KindOptions.Clear();
            var current = DocumentKindField.Get(document);
            if (current is null)
            {
                KindOptions.Add(new KindOption(null, Loc.T("kind.none"), "folder", "#8A8A8A"));
            }

            foreach (var kind in ProjectKinds.InOrder(info).Where(kind => current == kind || ProjectKinds.IsEnabled(info, kind)))
            {
                var label = ProjectKinds.SettingOf(info, kind)?.Label;
                KindOptions.Add(new KindOption(kind, string.IsNullOrWhiteSpace(label) ? Loc.T(DocumentKinds.LabelKey(kind)) : label,
                    ProjectKinds.IconOf(info, kind), ProjectKinds.ColorOf(info, kind)));
            }

            var documentStatus = DocumentStatusField.Get(document);
            SelectedStatus = StatusOptions.FirstOrDefault(option => option.Status == documentStatus);
            SelectedKind = KindOptions.FirstOrDefault(option => option.Kind == current);
        }
        finally
        {
            _applying = false;
        }
    }

    [RelayCommand]
    private void SetStatus(StatusOption? option)
    {
        // Choosing Out for a document that is already out changes no status, so the hand-off is edited instead.
        if (option is { Status: DocumentStatus.Out } && ReferenceEquals(option, SelectedStatus) && _dialogs is not null)
        {
            _ = HandOffAsync();
            return;
        }

        SelectedStatus = option;
    }

    /// <summary>The open document with the fields it had when it was opened or last saved; null when there is none.</summary>
    public Document? OpenedDocument => _document;

    /// <summary>Title of the open document; empty when there is none.</summary>
    [ObservableProperty]
    private string _documentTitle = string.Empty;

    /// <summary>A message instead of the text (nothing chosen, could not open) or about the last save; empty when all is well.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsProblem))]
    private string _message;

    /// <summary>A message about the last save is shown above the text while a document is open.</summary>
    public bool ShowsProblem => HasDocument && Message.Length > 0;

    /// <summary>"Unsaved changes" or "Saved"; empty without a document.</summary>
    public string StatusText => !HasDocument ? string.Empty : IsDirty ? Loc.T("editor.unsaved") : Notice.Length > 0 ? Notice : Loc.T("editor.saved");

    public Task OpenAsync(DocumentItem? item) => OpenPathAsync(item?.Path);

    /// <summary>
    /// Closes the open document (saving it first) and shows a message in its place, e.g. about a deleted document. With
    /// <paramref name="readOnlyMarkdown"/> the text is shown rendered and read only below the message (a deleted document).
    /// </summary>
    public async Task ShowMessageAsync(string message, string readOnlyMarkdown = "")
    {
        var version = ++_version;
        if (IsDirty && !await TrySaveAsync())
        {
            return;
        }

        if (version == _version)
        {
            Close(message);
            DeletedMarkdown = readOnlyMarkdown;
        }
    }

    /// <summary>The text of a deleted document, rendered read only in place of the editor; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDeleted), nameof(ShowsEmptyMessage))]
    private string _deletedMarkdown = string.Empty;

    /// <summary>A deleted document is shown in the viewer instead of the editor.</summary>
    public bool ShowsDeleted => !HasDocument && DeletedMarkdown.Length > 0;

    /// <summary>The message stands alone in the middle of the area: no document is open and no deleted one is shown.</summary>
    public bool ShowsEmptyMessage => !HasDocument && !ShowsDeleted;

    /// <summary>Opens the document with this path (relative to the projects folder); null closes the open one.</summary>
    public Task OpenPathAsync(string? path) => OpenPathAsync(path, reload: false);

    private async Task OpenPathAsync(string? path, bool reload)
    {
        // The list shows the same document again after it was refreshed: nothing to reopen (and the cursor stays where it is).
        if (!reload && path is not null && HasDocument && string.Equals(_document?.RelativePath, path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var version = ++_version;

        if (IsDirty && !await TrySaveAsync())
        {
            return; // the text stays, with the message about why it was not saved
        }

        if (version != _version)
        {
            return;
        }

        if (path is null || _workspace.Current is not { } session)
        {
            Close(Loc.T("editor.selectDocument"));
            return;
        }

        var repository = session.ProjectDocuments;
        Document? document;
        try
        {
            document = await repository.LoadAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentFormatException)
        {
            document = null;
        }

        if (version != _version)
        {
            return;
        }

        if (document is null)
        {
            Close(Loc.T("editor.openFailed"));
            return;
        }

        ProjectInfo? info = null;
        if (ProjectStatuses.ProjectOf(document.FolderPath) is { } project)
        {
            try
            {
                info = await session.ProjectInfos.GetAsync(project);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the boxes then offer every status and type
            }

            if (version != _version)
            {
                return;
            }
        }

        _repository = repository;
        _document = document;
        SavedText = document.Content;
        DocumentTitle = document.Title;
        HasDocument = true;
        Notice = string.Empty;
        ShowOptions(document, info);
        ShowMarks(document);
        // The default mode of the settings: every document opens in it; a switch by hand lasts until the next document.
        // Not on a reload of the same document (after our own save, an external change), nor when the document that was open comes back
        // (refreshing the tree and the list after a save empties the selection for a moment): the mode chosen by hand stays.
        var sameDocument = string.Equals(_lastOpenedPath, path, StringComparison.OrdinalIgnoreCase);
        _lastOpenedPath = path;
        if (!reload && !sameDocument)
        {
            IsPreviewMode = session.Settings.DocumentOpenMode switch
            {
                DocumentOpenMode.Edit => false,
                DocumentOpenMode.Preview or DocumentOpenMode.BlockEdit => true,
                _ => IsPreviewMode,
            };
            switch (session.Settings.DocumentOpenMode)
            {
                case DocumentOpenMode.Preview:
                    IsBlockEditOn = false;
                    break;
                case DocumentOpenMode.BlockEdit:
                    IsAuthorshipOn = false; // both put their marks on the same blocks
                    IsBlockEditOn = true;
                    break;
            }
        }

        IsPeekOpen = false; // another document: the block preview goes away
        PeekMarkdown = string.Empty;
        Message = string.Empty;
        OnPropertyChanged(nameof(OpenedDocument));
        LoadedText = document.Content;
        Text = document.Content;
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>Documents are saved by themselves, unless the setting is off.</summary>
    protected override bool AutoSaveEnabled => HasDocument && _workspace.Current?.Settings.AutoSave == true;

    private readonly SemaphoreSlim _saveGate = new(1, 1);

    private string? _lastOpenedPath;

    /// <summary>Saves the text; false (with a message) when it could not be saved. One save at a time: a save by itself and one by hand must not overlap.</summary>
    public override async Task<bool> TrySaveAsync()
    {
        await _saveGate.WaitAsync();
        try
        {
            return await SaveCoreAsync();
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private async Task<bool> SaveCoreAsync()
    {
        if (_document is null || _repository is null)
        {
            return true;
        }

        var text = Text;
        var previous = _document.Content;
        try
        {
            _document.Content = text;
            await _repository.SaveAsync(_document);
        }
        catch (DocumentConflictException)
        {
            _document.Content = previous;
            Message = Loc.T("editor.conflict");
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _document.Content = previous;
            Message = Loc.F("editor.saveFailed", ex.Message);
            return false;
        }

        SavedText = text;
        Message = string.Empty;
        OnPropertyChanged(nameof(OpenedDocument)); // saving changed its dates and signature
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(StatusText));
        SaveCommand.NotifyCanExecuteChanged();
        _ = RefreshAuthorshipAsync(); // the save added a version
        if (_document.RelativePath is { } savedPath)
        {
            _workspace.NotifyDocumentSaved(this, savedPath);
        }

        return true;
    }

    private void Close(string message)
    {
        _document = null;
        OnPropertyChanged(nameof(OpenedDocument));
        _repository = null;
        SavedText = string.Empty;
        _applying = true;
        StatusOptions.Clear();
        KindOptions.Clear();
        SelectedStatus = null;
        SelectedKind = null;
        _applying = false;
        DocumentTitle = string.Empty;
        HasDocument = false;
        ShowMarks(null);
        IsPeekOpen = false;
        PeekMarkdown = string.Empty;
        LoadedText = string.Empty;
        Text = string.Empty;
        DeletedMarkdown = string.Empty;
        Message = message;
    }
}
