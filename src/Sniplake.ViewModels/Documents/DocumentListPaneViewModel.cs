using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Documents;

/// <summary>The documents that lie directly in the folder chosen in the tree (not those of its subfolders), newest change first.</summary>
public sealed partial class DocumentListPaneViewModel : PaneViewModel
{
    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly FolderTreePaneViewModel _folders;
    private int _version;

    public DocumentListPaneViewModel(WorkspaceContext workspace, NavigationPaneViewModel navigation, FolderTreePaneViewModel folders)
        : base(MainLayout.Documents, Loc.T("layout.documents"), order: 2, width: 300, minWidth: 200)
    {
        _workspace = workspace;
        _navigation = navigation;
        _folders = folders;
        _emptyText = Loc.T("documents.selectFolder");
        _toolbar = new DocumentListToolbarViewModel(this);
        ToolbarSpanToId = MainLayout.Editor;

        _workspace.Changed += (_, _) => _ = RefreshAsync();
        _folders.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FolderTreePaneViewModel.SelectedNode))
            {
                OnPropertyChanged(nameof(ListTitle));
                OnPropertyChanged(nameof(CanCreate));
                OnPropertyChanged(nameof(CanCreateFolder));
                OnPropertyChanged(nameof(InBin));
                OnPropertyChanged(nameof(ShowDocumentMenu));
                _ = RefreshAsync();
            }
        };
        // The tree takes a moment to show the folders of the new section; until it selects one, there is nothing to list.
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                OnPropertyChanged(nameof(NewLabel));
                OnPropertyChanged(nameof(NewTip));
                OnPropertyChanged(nameof(ShowStatusFilter));
                OnPropertyChanged(nameof(ShowFocusItems));
                OnPropertyChanged(nameof(HasStatusFilter));
                OnPropertyChanged(nameof(ListTitle));
                Clear();
            }
        };
    }

    /// <summary>The documents shown (without the group headers).</summary>
    private readonly DocumentListToolbarViewModel _toolbar;

    /// <summary>The toolbar over the list and the editor.</summary>
    public override object? Toolbar => _toolbar;

    public ObservableCollection<DocumentItem> Items { get; } = [];

    /// <summary>What the list draws: the documents with a header row before each group.</summary>
    public ObservableCollection<DocumentRow> Rows { get; } = [];

    /// <summary>The actions of the context menu and the buttons; set when the layout is made.</summary>
    public Sniplake.ViewModels.Actions.ContentCommands? Commands { get; set; }

    public string OpenInWindowLabel { get; } = Loc.T("menu.openInWindow");

    public string MoveLabel { get; } = Loc.T("menu.moveTo");

    public string RenameLabel { get; } = Loc.T("common.rename");

    public string DeleteLabel { get; } = Loc.T("common.delete");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNarrowToDocument), nameof(ShowWidenDocument))]
    private DocumentItem? _selectedItem;

    /// <summary>Density of the list: 0 compact (title), 1 medium (title and preview), 2 full (title, preview and details). Kept in the settings, like in the Windows app.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCompactView), nameof(IsMediumView), nameof(IsFullView), nameof(ShowPreviewLine))]
    private int _listViewMode = 1;

    public bool IsCompactView => ListViewMode == 0;

    public bool IsMediumView => ListViewMode == 1;

    public bool IsFullView => ListViewMode == 2;

    /// <summary>The second line (preview) is drawn in the medium and full views.</summary>
    public bool ShowPreviewLine => ListViewMode != 0;

    public string ListViewLabel { get; } = Loc.T("main.listView");

    /// <summary>The names of the three densities, in the order of <see cref="ListViewMode"/>.</summary>
    public IReadOnlyList<string> ListViewNames { get; } =
        [Loc.T("main.listViewCompact"), Loc.T("main.listViewMedium"), Loc.T("main.listViewFull")];

    private bool _modeLoaded;

    partial void OnListViewModeChanged(int value) => _ = SaveListViewModeAsync();

    /// <summary>Takes the density from the settings the first time a workspace is there (nothing is written back).</summary>
    private void LoadListViewMode(WorkspaceSession session)
    {
        if (_modeLoaded)
        {
            return;
        }

        _modeLoaded = true;
        ListViewMode = Math.Clamp(session.Settings.ListViewMode, 0, 2);
        Grouping = Enum.IsDefined((ListGrouping)session.Settings.ListGrouping) ? (ListGrouping)session.Settings.ListGrouping : ListGrouping.Kind;
        // The filter the person chose in the settings; it is only the start, the list can be filtered otherwise from then on.
        StatusFilter = StatusFilters.Resolve(session.Settings.DefaultStatusFilter, session.Settings.DefaultFilterAnyStatus);
    }

    /// <summary>How the documents are grouped; kept in the settings, like in the Windows app.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupByKind), nameof(GroupByStatus), nameof(GroupByNone))]
    private ListGrouping _grouping = ListGrouping.Kind;

    public bool GroupByKind => Grouping == ListGrouping.Kind;

    public bool GroupByStatus => Grouping == ListGrouping.Status;

    public bool GroupByNone => Grouping == ListGrouping.None;

    public string GroupHeaderLabel { get; } = Loc.T("group.header");

    public string GroupKindLabel { get; } = Loc.T("group.kind");

    public string GroupStatusLabel { get; } = Loc.T("group.status");

    public string GroupNoneLabel { get; } = Loc.T("group.none");

    partial void OnGroupingChanged(ListGrouping value)
    {
        _ = SaveListViewModeAsync();
        _ = RefreshAsync();
    }

    [RelayCommand]
    private void SetGrouping(string? grouping)
    {
        if (int.TryParse(grouping, out var value) && Enum.IsDefined((ListGrouping)value))
        {
            Grouping = (ListGrouping)value;
        }
    }

    private readonly SemaphoreSlim _saveGate = new(1, 1);

    // One save at a time, each writing the density as it is when its turn comes, so the last choice is the one that stays.
    private async Task SaveListViewModeAsync()
    {
        if (!_modeLoaded || _workspace.Current?.SettingsService is not { } service)
        {
            return; // the value that was just read from the settings, or no place to keep it
        }

        await _saveGate.WaitAsync();
        try
        {
            var settings = await service.LoadAsync();
            if (settings.ListViewMode != ListViewMode || settings.ListGrouping != (int)Grouping)
            {
                settings.ListViewMode = ListViewMode;
                settings.ListGrouping = (int)Grouping;
                await service.SaveAsync(settings);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the density still applies for this run
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>The name of the folder whose documents are listed (the heading of the toolbar).</summary>
    public string ListTitle => _folders.SelectedNode?.Title ?? string.Empty;

    public string NewLabel => Loc.T("main.newDocument");

    public string NewTip => Loc.T("main.newDocumentTip");

    /// <summary>The list shows the deleted documents of a project: its menu restores or deletes them instead.</summary>
    public bool InBin => _folders.SelectedNode is { IsBin: true };

    public bool ShowDocumentMenu => !InBin;

    /// <summary>The documents chosen in the list (one or, with Ctrl or Shift, several); the group headers are never in it.</summary>
    public IReadOnlyList<DocumentItem> SelectedItems { get; private set; } = [];

    /// <summary>More than one document is chosen: the context menu then offers only what works on all of them.</summary>
    public bool HasMultipleSelected => SelectedItems.Count > 1;

    /// <summary>The entries of the context menu that work on one document only.</summary>
    public bool ShowSingleDocumentMenu => ShowDocumentMenu && !HasMultipleSelected;

    /// <summary>Called by the view when the choice in the list changes.</summary>
    public void SetSelectedItems(IEnumerable<DocumentItem> items)
    {
        SelectedItems = [.. items];
        OnPropertyChanged(nameof(SelectedItems));
        OnPropertyChanged(nameof(HasMultipleSelected));
        OnPropertyChanged(nameof(ShowSingleDocumentMenu));
        OnPropertyChanged(nameof(ShowNarrowToDocument));
        OnPropertyChanged(nameof(ShowWidenDocument));
    }

    public string RestoreLabel { get; } = Loc.T("bin.restore");

    public string DeletePermanentlyLabel { get; } = Loc.T("bin.deletePermanently");

    public bool CanCreate => _folders.SelectedNode is { CanCreateDocumentIn: true };

    /// <summary>The "+" menu offers a new folder where the tree does (a project or a folder).</summary>
    public bool CanCreateFolder => _folders.SelectedNode is { CanCreateFolderIn: true };

    public string NewFolderLabel { get; } = Loc.T("menu.newFolder");

    /// <summary>The types the project of the selected folder uses, for the "+" menu (empty outside a project or when it uses none).</summary>
    public async Task<IReadOnlyList<KindOption>> NewKindsAsync()
    {
        if (_workspace.Current is not { } session || _folders.SelectedNode is not { } node
            || ProjectStatuses.ProjectOf(node.Path) is not { } project)
        {
            return [];
        }

        try
        {
            return NewItemViewModel.KindOptionsOf(await session.ProjectInfos.GetAsync(project));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Only flagged documents are listed (the order does not change).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FlagFilterTip))]
    private bool _onlyFlagged;

    public string FlagFilterTip { get; } = Loc.T("main.filterFlagged");

    partial void OnOnlyFlaggedChanged(bool value)
    {
        _folders.SetCountFilter(StatusFilter, value);
        _ = RefreshAsync();
    }

    /// <summary>The value of <see cref="StatusFilter"/> that hides closed documents (obsolete, or out and not expected back).</summary>
    public const string NotClosedFilter = StatusFilters.NotClosed;

    /// <summary>The value of <see cref="StatusFilter"/> that hides only the obsolete documents (open, finished and out ones stay).</summary>
    public const string NotObsoleteFilter = StatusFilters.NotObsolete;

    /// <summary>Which status is listed: empty for all, <see cref="NotClosedFilter"/>, or the key of one status.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusFilter), nameof(StatusFilterText), nameof(StatusFilterIsNotClosed), nameof(StatusFilterIsNotObsolete), nameof(StatusFilterIsGroup), nameof(StatusFilterIsAll),
        nameof(FilterIsDraft), nameof(FilterIsEditing), nameof(FilterIsDone), nameof(FilterIsOut), nameof(FilterIsObsolete))]
    private string _statusFilter = NotClosedFilter;

    /// <summary>Order by status (editing, draft, done, out, obsolete) instead of by the last change.</summary>
    [ObservableProperty]
    private bool _sortByStatus;

    partial void OnStatusFilterChanged(string value)
    {
        _folders.SetCountFilter(value, OnlyFlagged);
        _ = RefreshAsync();
    }

    partial void OnSortByStatusChanged(bool value) => _ = RefreshAsync();

    /// <summary>The status filter and order apply to the documents of a project only.</summary>
    public bool ShowStatusFilter => true;

    public bool HasStatusFilter => ShowStatusFilter && StatusFilter.Length > 0;

    public bool StatusFilterIsAll => StatusFilter.Length == 0;

    public bool StatusFilterIsNotClosed => StatusFilter == NotClosedFilter;

    public bool StatusFilterIsNotObsolete => StatusFilter == NotObsoleteFilter;

    /// <summary>Both groups of statuses get the neutral colour of the badge.</summary>
    public bool StatusFilterIsGroup => StatusFilterIsNotClosed || StatusFilterIsNotObsolete;

    public bool FilterIsDraft => StatusFilter == "draft";

    public bool FilterIsEditing => StatusFilter == "editing";

    public bool FilterIsDone => StatusFilter == "done";

    public bool FilterIsOut => StatusFilter == "out";

    public bool FilterIsObsolete => StatusFilter == "obsolete";

    /// <summary>The badge next to the filter button.</summary>
    public string StatusFilterText => StatusFilter switch
    {
        "draft" => Loc.T("status.draft"),
        "editing" => Loc.T("status.editing"),
        "done" => Loc.T("status.done"),
        "out" => Loc.T("status.out"),
        "obsolete" => Loc.T("status.obsolete"),
        NotClosedFilter => Loc.T("status.filter.notClosed"),
        NotObsoleteFilter => Loc.T("status.filter.notObsolete"),
        _ => string.Empty,
    };

    public string StatusFilterTip { get; } = Loc.T("status.filterTip");

    public string StatusAllLabel { get; } = Loc.T("status.filter.all");

    public string StatusNotClosedLabel { get; } = Loc.T("status.filter.notClosed");

    public string StatusNotObsoleteLabel { get; } = Loc.T("status.filter.notObsolete");

    public string StatusSortLabel { get; } = Loc.T("status.sort");

    public string DraftLabel { get; } = Loc.T("status.draft");

    public string EditingLabel { get; } = Loc.T("status.editing");

    public string DoneLabel { get; } = Loc.T("status.done");

    public string OutLabel { get; } = Loc.T("status.out");

    public string ObsoleteLabel { get; } = Loc.T("status.obsolete");

    [RelayCommand]
    private void SetStatusFilter(string? filter) => StatusFilter = filter ?? string.Empty;

    [RelayCommand]
    private void SetListViewMode(string? mode)
    {
        if (int.TryParse(mode, out var value))
        {
            ListViewMode = Math.Clamp(value, 0, 2);
        }
    }

    [RelayCommand]
    private void ToggleSortByStatus() => SortByStatus = !SortByStatus;

    private static int StatusRank(DocumentStatus? status) => status switch
    {
        DocumentStatus.Editing => 0,
        DocumentStatus.Draft => 1,
        DocumentStatus.Done => 2,
        DocumentStatus.Out => 3,
        DocumentStatus.Obsolete => 4,
        _ => 5,
    };

    private IReadOnlyList<DocumentItem> Filtered(IReadOnlyList<DocumentItem> items)
    {
        IEnumerable<DocumentItem> result = items;
        if (OnlyFlagged)
        {
            result = result.Where(item => item.Flagged);
        }

        if (StatusFilter.Length > 0)
        {
            result = result.Where(item => item.Status is { } status
                ? StatusFilters.Matches(StatusFilter, status, item.ExpectReturn)
                : StatusFilter is NotClosedFilter or NotObsoleteFilter);
        }

        if (SortByStatus)
        {
            result = result.OrderBy(item => StatusRank(item.Status)).ThenBy(item => item.Title, NaturalStringComparer.Instance);
        }

        return result.ToList();
    }

    /// <summary>
    /// The rows of the list: the documents ordered by the chosen grouping (the order inside a group stays as it was), with a header row
    /// before each group: the type (in the order of the project's settings) or the status.
    /// </summary>
    private async Task<IReadOnlyList<DocumentRow>> GroupedAsync(WorkspaceSession session, IReadOnlyList<DocumentItem> items)
    {
        if (Grouping == ListGrouping.None || items.Count == 0)
        {
            return [.. items];
        }

        if (Grouping == ListGrouping.Status)
        {
            return WithHeaders(items.OrderBy(item => StatusRank(item.Status)).ToList(), item => item.Status is { } status ? (int)status : -1,
                (item, count) => item.Status is { } status
                    ? new DocumentGroupHeader(DocumentStatusField.Label(status), Loc.T($"status.{DocumentStatusField.Key(status)}.short"), count, string.Empty, item.StatusKey)
                    : new DocumentGroupHeader(string.Empty, string.Empty, count, string.Empty, string.Empty));
        }

        ProjectInfo? info = null;
        if (ProjectStatuses.ProjectOf(items[0].FolderPath) is { } project)
        {
            try
            {
                info = await session.ProjectInfos.GetAsync(project);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the types then keep their default names and colours
            }
        }

        var order = ProjectKinds.InOrder(info).ToList();
        int Rank(DocumentItem item) => item.Kind is { } kind ? order.IndexOf(kind) : order.Count;
        return WithHeaders(items.OrderBy(Rank).ToList(), item => item.Kind is { } kind ? (int)kind : -1, (item, count) =>
        {
            if (item.Kind is not { } kind)
            {
                return new DocumentGroupHeader(Loc.T("kind.none"), string.Empty, count, "#8A8A8A", string.Empty);
            }

            var label = ProjectKinds.SettingOf(info, kind)?.Label;
            return new DocumentGroupHeader(string.IsNullOrWhiteSpace(label) ? Loc.T(DocumentKinds.LabelKey(kind)) : label,
                ProjectKinds.OwnPurposeOf(info, kind) ?? Loc.T(DocumentKinds.LabelKey(kind) + ".desc"),
                count, ProjectKinds.ColorOf(info, kind), string.Empty);
        });
    }

    /// <summary>Puts a header before each run of documents with the same group key.</summary>
    private static List<DocumentRow> WithHeaders(List<DocumentItem> items, Func<DocumentItem, int> key, Func<DocumentItem, int, DocumentGroupHeader> header)
    {
        var rows = new List<DocumentRow>();
        for (var i = 0; i < items.Count; i++)
        {
            if (i == 0 || key(items[i]) != key(items[i - 1]))
            {
                var count = 1;
                while (i + count < items.Count && key(items[i + count]) == key(items[i]))
                {
                    count++;
                }

                rows.Add(header(items[i], count));
            }

            rows.Add(items[i]);
        }

        return rows;
    }

    /// <summary>The document the AI focus is narrowed to gets its badge.</summary>
    private async Task<IReadOnlyList<DocumentItem>> MarkFocusAsync(WorkspaceSession session, IReadOnlyList<DocumentItem> items)
    {
        if (session.Focus is { } focus)
        {
            await focus.LoadAsync();
            if (focus.Kind == FocusKind.Document && focus.ScopeFullPath.Length > 0)
            {
                foreach (var item in items.Where(i => i.Path.Equals(focus.ScopeFullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    item.IsMcpScope = true;
                }
            }
        }

        return items;
    }

    public string NarrowToDocumentLabel { get; } = Loc.T("menu.setMcpScopeDoc");

    public string WidenLabel { get; } = Loc.T("menu.removeMcpScope");

    public string AiScopeLabel { get; } = Loc.T("tree.aiScope");

    public string ScopeTip { get; } = Loc.T("menu.mcpScopeTip");

    /// <summary>The focus items of the context menu are for the documents of a project.</summary>
    public bool ShowFocusItems => true;

    public bool ShowNarrowToDocument => SelectedItem is { IsMcpScope: false, IsBin: false } && !HasMultipleSelected;

    public bool ShowWidenDocument => SelectedItem is { IsMcpScope: true, IsBin: false } && !HasMultipleSelected;

    /// <summary>What the list says instead of documents: no folder chosen, or nothing in it. Empty while there are documents.</summary>
    [ObservableProperty]
    private string _emptyText;

    public async Task RefreshAsync()
    {
        var version = ++_version;
        var session = _workspace.Current;
        var folder = _folders.SelectedNode;
        if (session is not null)
        {
            // Before anything else: the badge next to the filter button shows the default filter even while no folder is chosen.
            LoadListViewMode(session);
        }

        if (session is null || folder is null)
        {
            Show([], [], Loc.T("documents.selectFolder"));
            return;
        }

        if (folder.IsProjectsRoot)
        {
            Show([], [], Loc.T("main.emptyProjectsRoot")); // documents live inside projects
            return;
        }

        if (folder.Kind == FolderNodeKind.Project)
        {
            Show([], [], Loc.T("main.emptyProject")); // the documents of its root are under "General", the others in their folders
            return;
        }

        if (folder.IsBin)
        {
            var deleted = (await session.Bin.ListAsync(folder.Path)).Select(item => new DocumentItem(item)).ToList();
            if (version != _version)
            {
                return;
            }

            var chosen = SelectedItem?.Bin?.BinId;
            Show(deleted, [.. deleted], Loc.T("bin.emptyList"));
            SelectedItem = chosen is null ? null : Items.FirstOrDefault(item => item.Bin?.BinId == chosen);
            return;
        }

        var loaded = await LoadAsync(session.ProjectDocuments, folder, McpSettingsRules.NormalizeTag(session.Settings.McpDocumentTag));
        // An "Out" view lists what is out whatever the status filter says (the filter would hide all of it).
        var rows = await GroupedAsync(session, folder.Kind is FolderNodeKind.Out or FolderNodeKind.OutGroup ? loaded : Filtered(loaded));
        var items = await MarkFocusAsync(session, rows.OfType<DocumentItem>().ToList());
        if (version != _version)
        {
            return;
        }

        var selected = SelectedItem?.Path ?? (_restore ? _lastPath : null);
        _restore = false;
        Show(items, rows, Loc.T("documents.empty"));
        SelectedItem = selected is null ? null : Items.FirstOrDefault(item => item.Path.Equals(selected, StringComparison.OrdinalIgnoreCase));
    }

    // The document chosen last. The tree and the list lose their selection when another section is shown (the view empties them
    // before this ViewModel hears about it), so the document is chosen again when the folder comes back.
    private string? _lastPath;
    private bool _restore;

    partial void OnSelectedItemChanged(DocumentItem? value)
    {
        if (value is not null)
        {
            _lastPath = value.Path;
        }
    }

    private void Clear()
    {
        _version++;
        _restore = _lastPath is not null;
        SelectedItem = null;
        Show([], [], Loc.T("documents.selectFolder"));
    }

    private void Show(IReadOnlyList<DocumentItem> items, IReadOnlyList<DocumentRow> rows, string emptyText)
    {
        // Only what differs is changed, so the list does not flash when it is read again after a save.
        CollectionSynchronizer.Sync(Rows, rows, row => row.Key, (shown, read) => shown.ShowsSameAs(read));
        var kept = Rows.OfType<DocumentItem>().ToList();
        if (!kept.SequenceEqual(Items))
        {
            Items.Clear();
            foreach (var item in kept)
            {
                Items.Add(item);
            }
        }

        EmptyText = items.Count == 0 ? emptyText : string.Empty;
    }

    private static async Task<IReadOnlyList<DocumentItem>> LoadAsync(IDocumentRepository repository, FolderNode folder, string? reservedTag)
    {
        var folderPath = folder.Path;
        try
        {
            var result = await repository.LoadAllAsync();
            IEnumerable<Document> documents = folder.Kind switch
            {
                // Only what lies in the project's own folder.
                FolderNodeKind.Unsorted => result.Documents.Where(d => d.FolderPath.Equals(folderPath, StringComparison.OrdinalIgnoreCase)),
                FolderNodeKind.Out => FolderTreeBuilder.OutDocuments(folderPath, result.Documents),
                FolderNodeKind.OutGroup => FolderTreeBuilder.OutDocuments(folderPath, result.Documents)
                    .Where(d => string.Equals(DocumentStatusField.GetOutFor(d) ?? string.Empty, folder.OutPurpose ?? string.Empty,
                        StringComparison.CurrentCultureIgnoreCase)),
                // Only what lies directly in the folder: a folder does not list the documents of its subfolders.
                _ => result.Documents.Where(document => document.FolderPath.Equals(folderPath, StringComparison.OrdinalIgnoreCase)),
            };
            return documents
                .OrderByDescending(document => document.Updated ?? DateTime.MinValue)
                .ThenBy(document => document.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(document => new DocumentItem(document, reservedTag))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
