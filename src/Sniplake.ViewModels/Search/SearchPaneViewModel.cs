using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Search;

/// <summary>A value with its localized label, for the combo boxes of the search page.</summary>
public sealed record SearchChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A status the search can be limited to, or one of the two choices without a status (current only, any); only a status has a coloured dot.</summary>
public sealed record SearchStatusChoice(string Value, string Label)
{
    public bool IsDraft => Value == "draft";
    public bool IsEditing => Value == "editing";
    public bool IsDone => Value == "done";
    public bool IsOut => Value == "out";
    public bool IsObsolete => Value == "obsolete";

    public override string ToString() => Label;
}

/// <summary>Quick choices for the date range of the search page.</summary>
public enum DatePreset
{
    Any,
    Today,
    Last7Days,
    Last30Days,
    ThisYear,
    Custom,
}

/// <summary>A tag that can be ticked as a criterion.</summary>
public sealed partial class TagChoice : ObservableObject
{
    public TagChoice(string name, bool isSelected)
    {
        Name = name;
        _isSelected = isSelected;
    }

    public string Name { get; }

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// The advanced search page: the criteria (text, where, tags, status, which parts, date, order) and the results they produce, like the
/// page of the Windows app. It takes the place of the folders, the list and the editor while the Search section is chosen. What the Windows app
/// searches besides documents does not exist here.
/// </summary>
public sealed partial class SearchPaneViewModel : PaneViewModel
{
    public const string PaneId = "search";

    private static readonly HashSet<string> CriteriaProperties =
    [
        nameof(QueryText), nameof(InTitle), nameof(InContent), nameof(InTags), nameof(InFolder),
        nameof(MatchAny), nameof(WholeWords), nameof(RequireAllTags),
        nameof(DateKind), nameof(From), nameof(To), nameof(SortOrder), nameof(Descending), nameof(StatusFilter),
    ];

    /// <summary>Status choice meaning "any status, closed documents included".</summary>
    private const string AnyStatus = "";

    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(180);

    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileSearching;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private WorkspaceSession? _session;
    private AdvancedSearchService? _search;
    private CancellationTokenSource? _debounce;
    private bool _isActive;
    private bool _applyingPreset;
    private bool _refreshingChoices;
    private readonly object _choicesLock = new();
    private bool _hasSearched = true; // results are listed from the start
    private int _loadVersion;

    public SearchPaneViewModel(WorkspaceContext workspace, NavigationPaneViewModel navigation, IReadOnlyList<PaneViewModel> hiddenWhileSearching)
        : base(PaneId, Loc.T("search.title"), order: 4, width: null, minWidth: 560)
    {
        _workspace = workspace;
        _navigation = navigation;
        _hiddenWhileSearching = hiddenWhileSearching;
        IsVisible = false;

        DateKinds =
        [
            new(SearchDateKind.Updated, Loc.T("search.dateUpdated")),
            new(SearchDateKind.Created, Loc.T("search.dateCreated")),
        ];
        Presets =
        [
            new(DatePreset.Any, Loc.T("search.presetAny")),
            new(DatePreset.Today, Loc.T("search.presetToday")),
            new(DatePreset.Last7Days, Loc.T("search.preset7")),
            new(DatePreset.Last30Days, Loc.T("search.preset30")),
            new(DatePreset.ThisYear, Loc.T("search.presetYear")),
            new(DatePreset.Custom, Loc.T("search.presetCustom")),
        ];
        StatusChoices =
        [
            new(DocumentListPaneViewModel.NotClosedFilter, Loc.T("status.filter.notClosed")),
            new(DocumentListPaneViewModel.NotObsoleteFilter, Loc.T("status.filter.notObsolete")),
            new(AnyStatus, Loc.T("status.filter.all")),
            .. new[] { DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out, DocumentStatus.Obsolete }
                .Select(status => new SearchStatusChoice(DocumentStatusField.Key(status), DocumentStatusField.Label(status))),
        ];
        SortOrders =
        [
            new(AdvancedSortOrder.Relevance, Loc.T("search.sortRelevance")),
            new(AdvancedSortOrder.Updated, Loc.T("search.sortUpdated")),
            new(AdvancedSortOrder.Created, Loc.T("search.sortCreated")),
            new(AdvancedSortOrder.Title, Loc.T("search.sortTitle")),
            new(AdvancedSortOrder.Folder, Loc.T("search.sortFolder")),
        ];

        _workspace.Changed += (_, _) => PostToUi(OnWorkspaceChanged);
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                SetActive(_navigation.SelectedSection == MainSection.Search);
            }
        };
    }

    /// <summary>Raised when a result is opened (double click or Enter): the section, folder and document of the result are shown.</summary>
    public event EventHandler<SearchResult>? OpenRequested;

    /// <summary>Raised when a result should be opened in a window of its own (the form does that).</summary>
    public event EventHandler<SearchResult>? OpenInWindowRequested;

    // ---- Labels --------------------------------------------------------------------------------------------------

    public string TitleLabel { get; } = Loc.T("search.title");
    public string TextLabel { get; } = Loc.T("search.text");
    public string TextPlaceholder { get; } = Loc.T("search.textPlaceholder");
    public string SyntaxHint { get; } = Loc.T("search.syntaxHint");
    public string TagsLabel { get; } = Loc.T("search.tags");
    public string NoTagsLabel { get; } = Loc.T("search.noTags");
    public string ChooseTagsLabel { get; } = Loc.T("search.chooseTags");
    public string RemoveTagLabel { get; } = Loc.T("search.removeTag");
    public string TagsAllLabel { get; } = Loc.T("search.tagsAll");
    public string TagsAnyLabel { get; } = Loc.T("search.tagsAny");
    public string StatusLabel { get; } = Loc.T("status.field");
    public string MoreLabel { get; } = Loc.T("search.more");
    public string InLabel { get; } = Loc.T("search.in");
    public string InTitleLabel { get; } = Loc.T("search.in.title");
    public string InContentLabel { get; } = Loc.T("search.in.content");
    public string InTagsLabel { get; } = Loc.T("search.in.tags");
    public string InFolderLabel { get; } = Loc.T("search.in.folder");
    public string MatchLabel { get; } = Loc.T("search.match");
    public string MatchAllLabel { get; } = Loc.T("search.matchAll");
    public string MatchAnyLabel { get; } = Loc.T("search.matchAny");
    public string WholeWordsLabel { get; } = Loc.T("search.wholeWords");
    public string DateLabel { get; } = Loc.T("search.date");
    public string FromLabel { get; } = Loc.T("search.from");
    public string ToLabel { get; } = Loc.T("search.to");
    public string SortLabel { get; } = Loc.T("search.sort");
    public string DescendingLabel { get; } = Loc.T("search.descending");
    public string ResetLabel { get; } = Loc.T("search.reset");
    public string OpenTip { get; } = Loc.T("search.openTip");
    public string OpenInWindowLabel { get; } = Loc.T("menu.openInWindow");
    public string ReturnTip { get; } = Loc.T("status.out.returnTip");

    // ---- Criteria ------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private string _queryText = string.Empty;

    [ObservableProperty]
    private bool _inTitle = true;

    [ObservableProperty]
    private bool _inContent = true;

    [ObservableProperty]
    private bool _inTags = true;

    [ObservableProperty]
    private bool _inFolder = true;

    [ObservableProperty]
    private bool _matchAny;

    [ObservableProperty]
    private bool _wholeWords;

    [ObservableProperty]
    private bool _requireAllTags = true;

    [ObservableProperty]
    private SearchDateKind _dateKind = SearchDateKind.Updated;

    [ObservableProperty]
    private DatePreset _selectedPreset = DatePreset.Any;

    [ObservableProperty]
    private DateTime? _from;

    [ObservableProperty]
    private DateTime? _to;

    [ObservableProperty]
    private AdvancedSortOrder _sortOrder = AdvancedSortOrder.Relevance;

    [ObservableProperty]
    private bool _descending;

    /// <summary>
    /// Status of project documents, like the filter of the document list: <see cref="DocumentListPaneViewModel.NotClosedFilter"/> (default, closed
    /// documents are hidden), empty (any) or the key of one status (then only documents with it are listed).
    /// </summary>
    [ObservableProperty]
    private string _statusFilter = DocumentListPaneViewModel.NotClosedFilter;

    /// <summary>The "all terms" side of the radio pair whose other side is <see cref="MatchAny"/>.</summary>
    public bool MatchAll
    {
        get => !MatchAny;
        set => MatchAny = !value;
    }

    public bool RequireAnyTag
    {
        get => !RequireAllTags;
        set => RequireAllTags = !value;
    }

    partial void OnMatchAnyChanged(bool value) => OnPropertyChanged(nameof(MatchAll));

    partial void OnRequireAllTagsChanged(bool value) => OnPropertyChanged(nameof(RequireAnyTag));

    public IReadOnlyList<SearchChoice<SearchDateKind>> DateKinds { get; }

    public IReadOnlyList<SearchChoice<DatePreset>> Presets { get; }

    public IReadOnlyList<SearchChoice<AdvancedSortOrder>> SortOrders { get; }

    public IReadOnlyList<SearchStatusChoice> StatusChoices { get; }

    public ObservableCollection<TagChoice> Tags { get; } = [];

    /// <summary>The ticked tags; only these are shown on the page, the full list is picked in a flyout.</summary>
    public IReadOnlyList<TagChoice> SelectedTags => Tags.Where(tag => tag.IsSelected).ToList();

    public bool HasSelectedTags => Tags.Any(tag => tag.IsSelected);

    public bool HasTags => Tags.Count > 0;

    public bool HasNoTags => Tags.Count == 0;

    public bool ShowTagMode => Tags.Count(tag => tag.IsSelected) > 1;

    /// <summary>The "more options" part of the criteria (which parts of a document to look into, match mode, dates) is open.</summary>
    [ObservableProperty]
    private bool _showMore;

    // ---- Results -------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNone), nameof(ResultCountText))]
    private IReadOnlyList<SearchResultRow> _results = [];

    [ObservableProperty]
    private SearchResultRow? _selectedResult;

    public bool ShowNone => Results.Count == 0;

    /// <summary>Message of the empty list: a hint until a criterion has been entered, "nothing found" afterwards.</summary>
    public string EmptyText => Loc.T(_hasSearched ? "search.none" : "search.start");

    public string ResultCountText => Loc.F("search.resultCount", Results.Count);

    /// <summary>Opens a result: the section, folder and document of it are shown (the form does that).</summary>
    [RelayCommand]
    private void Open(SearchResultRow? row)
    {
        if (row is not null)
        {
            OpenRequested?.Invoke(this, row.Result);
        }
    }

    /// <summary>Opens a result in a window of its own, without leaving the search page.</summary>
    [RelayCommand]
    private void OpenInWindow(SearchResultRow? row)
    {
        if (row is not null)
        {
            OpenInWindowRequested?.Invoke(this, row.Result);
        }
    }

    /// <summary>Opens the result that is chosen in the list in a window of its own (Ctrl+Enter).</summary>
    public void OpenSelectedInWindow() => OpenInWindow(SelectedResult);

    /// <summary>Opens the result that is chosen in the list (Enter).</summary>
    public void OpenSelected() => Open(SelectedResult);

    [RelayCommand]
    private void RemoveTag(TagChoice? tag)
    {
        if (tag is not null)
        {
            tag.IsSelected = false;
        }
    }

    [RelayCommand]
    private void Reset()
    {
        QueryText = string.Empty;
        InTitle = InContent = InTags = InFolder = true;
        MatchAny = WholeWords = false;
        foreach (var tag in Tags)
        {
            tag.IsSelected = false;
        }

        RequireAllTags = true;
        StatusFilter = DefaultStatusFilter();
        DateKind = SearchDateKind.Updated;
        SelectedPreset = DatePreset.Any;
        SortOrder = AdvancedSortOrder.Relevance;
        Descending = false;

        // Back to the starting state: all items are listed again.
        CancelPending();
        _hasSearched = true;
        Run();
    }

    // ---- Showing the page ----------------------------------------------------------------------------------------

    /// <summary>
    /// The page is shown or left. While it is shown it takes the place of the folders, the list and the editor (the panes it hides come back
    /// as they were); the lists and the results are refreshed when it is shown (they are not kept up to date while hidden).
    /// </summary>
    private void SetActive(bool active)
    {
        if (active == _isActive)
        {
            return;
        }

        _isActive = active;
        if (active)
        {
            PageHiding.Hide(this, _hiddenWhileSearching);

            IsVisible = true;
            _ = LoadAsync();
        }
        else
        {
            IsVisible = false;
            PageHiding.Restore(this, _hiddenWhileSearching);
        }
    }

    private bool _filterApplied;

    /// <summary>The status filter chosen in the settings (open documents when nothing is chosen).</summary>
    private string DefaultStatusFilter() =>
        _workspace.Current?.Settings is { } settings
            ? StatusFilters.Resolve(settings.DefaultStatusFilter, settings.DefaultFilterAnyStatus)
            : DocumentListPaneViewModel.NotClosedFilter;

    private void OnWorkspaceChanged()
    {
        _session = null;
        _search = null;
        if (_isActive)
        {
            _ = LoadAsync(); // a page that is not shown loads when it is shown
        }
    }

    /// <summary>Reads every document into the index (it is only filled when read), then lists the choices and the results.</summary>
    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        var session = _workspace.Current;
        if (session is null)
        {
            Results = [];
            return;
        }

        if (!_filterApplied)
        {
            _filterApplied = true;
            StatusFilter = DefaultStatusFilter(); // the filter the person chose in the settings, the first time the page is shown
        }

        if (!ReferenceEquals(session, _session))
        {
            _session = session;
            _search = new AdvancedSearchService(session.Index);
            session.Index.Changed += (_, _) => PostToUi(() =>
            {
                // A page that is not shown is refreshed when it is shown.
                if (ReferenceEquals(_session, session) && _isActive)
                {
                    RefreshChoices();
                    ScheduleSearch();
                }
            });
        }

        await session.Index.ReloadAsync();
        if (version != _loadVersion || !_isActive)
        {
            return;
        }

        RefreshChoices();
        Run();
    }

    // ---- Running the search --------------------------------------------------------------------------------------

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && CriteriaProperties.Contains(name))
        {
            _hasSearched |= !_refreshingChoices;
            ScheduleSearch();
        }
    }

    partial void OnSelectedPresetChanged(DatePreset value)
    {
        if (value == DatePreset.Custom)
        {
            return;
        }

        var today = DateTime.Today;
        _applyingPreset = true;
        try
        {
            (DateTime? From, DateTime? To) range = value switch
            {
                DatePreset.Today => (today, today),
                DatePreset.Last7Days => (today.AddDays(-6), today),
                DatePreset.Last30Days => (today.AddDays(-29), today),
                DatePreset.ThisYear => (new DateTime(today.Year, 1, 1), today),
                _ => (null, null),
            };
            From = range.From;
            To = range.To;
        }
        finally
        {
            _applyingPreset = false;
        }
    }

    // A date picked by hand turns the quick choice into a custom range.
    partial void OnFromChanged(DateTime? value) => MarkCustomRange();

    partial void OnToChanged(DateTime? value) => MarkCustomRange();

    private void MarkCustomRange()
    {
        if (!_applyingPreset && SelectedPreset != DatePreset.Custom)
        {
            SelectedPreset = DatePreset.Custom;
        }
    }

    private void CancelPending()
    {
        _debounce?.Cancel();
        _debounce = null;
    }

    /// <summary>Searches a moment after the last change of a criterion, so typing does not search for every letter.</summary>
    private void ScheduleSearch()
    {
        if (!_isActive)
        {
            return;
        }

        CancelPending();
        var source = _debounce = new CancellationTokenSource();
        _ = DebouncedRunAsync(source.Token);
    }

    private async Task DebouncedRunAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(DebounceDelay, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Run();
    }

    /// <summary>Searches now (the wait of <see cref="ScheduleSearch"/> is over); used by the tests and by what must not wait.</summary>
    public void Run()
    {
        OnPropertyChanged(nameof(EmptyText));
        if (_search is null)
        {
            return;
        }

        if (!_hasSearched)
        {
            Results = [];
            return;
        }

        var criteria = new AdvancedSearchCriteria
        {
            Text = QueryText,
            In = (InTitle ? SearchIn.Title : 0) | (InContent ? SearchIn.Content : 0) | (InTags ? SearchIn.Tags : 0)
                 | (InFolder ? SearchIn.Folder : 0),
            TermMode = MatchAny ? SearchTermMode.Any : SearchTermMode.All,
            WholeWords = WholeWords,
            Tags = Tags.Where(tag => tag.IsSelected).Select(tag => tag.Name).ToList(),
            RequireAllTags = RequireAllTags,
            DateKind = DateKind,
            From = From,
            To = To,
            Statuses = DocumentStatusField.TryParse(StatusFilter, out var status) ? [status]
                : StatusFilter == DocumentListPaneViewModel.NotObsoleteFilter
                    ? [DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out]
                    : [],
            IncludeClosed = StatusFilter == AnyStatus,
            Sort = SortOrder,
            Descending = Descending,
        };

        Results = _search.Search(criteria).Select(hit => new SearchResultRow(hit)).ToList();
    }

    // ---- Tag list -------------------------------------------------------------------------------------

    private void RefreshChoices()
    {
        // Two loads can overlap (showing the page starts one, and a workspace or index change another) and without a
        // UI thread to marshal to (tests) both would rebuild the tag list at the same time.
        lock (_choicesLock)
        {
            if (_search is null)
            {
                return;
            }

            _refreshingChoices = true; // refreshing the lists is not a criterion change by the user
            try
            {
                RefreshTags(_search.GetTags());
            }
            finally
            {
                _refreshingChoices = false;
            }
        }
    }

    private void RefreshTags(IReadOnlyList<string> tags)
    {
        if (tags.SequenceEqual(Tags.Select(tag => tag.Name)))
        {
            return;
        }

        var selected = Tags.Where(tag => tag.IsSelected).Select(tag => tag.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var old in Tags)
        {
            old.PropertyChanged -= OnTagChanged;
        }

        Tags.Clear();
        foreach (var name in tags)
        {
            var choice = new TagChoice(name, selected.Contains(name));
            choice.PropertyChanged += OnTagChanged;
            Tags.Add(choice);
        }

        OnPropertyChanged(nameof(HasTags));
        OnPropertyChanged(nameof(HasNoTags));
        OnPropertyChanged(nameof(ShowTagMode));
        OnPropertyChanged(nameof(SelectedTags));
        OnPropertyChanged(nameof(HasSelectedTags));
    }

    private void OnTagChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TagChoice.IsSelected))
        {
            _hasSearched = true;
            OnPropertyChanged(nameof(ShowTagMode));
            OnPropertyChanged(nameof(SelectedTags));
            OnPropertyChanged(nameof(HasSelectedTags));
            ScheduleSearch();
        }
    }

    /// <summary>Runs on the thread of the form: what the services raise from another thread must not touch the page there.</summary>
    private void PostToUi(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
        {
            action();
        }
        else
        {
            _ui.Post(_ => action(), null);
        }
    }
}
