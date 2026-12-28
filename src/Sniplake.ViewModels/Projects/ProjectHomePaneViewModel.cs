using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.ViewModels.Actions;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Projects;

/// <summary>The colour of a number card of the project page: the statuses' own colours, grey for all documents.</summary>
public enum TileColor { Neutral, Editing, Out, Obsolete }

/// <summary>One number of the project page: what it counts, what that means and the count.</summary>
public sealed record ProjectNumberTile(string Label, string Hint, string Value, TileColor Color)
{
    // The view colours the card with the class of its colour.
    public bool IsNeutral => Color == TileColor.Neutral;
    public bool IsEditing => Color == TileColor.Editing;
    public bool IsOut => Color == TileColor.Out;
    public bool IsObsolete => Color == TileColor.Obsolete;
}

/// <summary>A document in one of the lists of the project page: where it lies, in what status, and what is worth saying about it (a date, days waiting).</summary>
public sealed record ProjectDocumentRow(string Path, string FolderPath, string Title, string Place, string StatusLabel, string Detail);

/// <summary>A titled list of documents on the project page (changed lately, awaiting a return, forgotten).</summary>
public sealed record ProjectDocumentGroup(string Title, string Icon, IReadOnlyList<ProjectDocumentRow> Rows);

/// <summary>
/// The page of a project: it takes the place of the list and the editor while the project's own node is chosen in the tree (the
/// documents of its root are under "General", the others in their folders, so the project node lists nothing). Shows how many
/// documents there are, how many are in progress and await a return, and four lists: flagged, handed off and awaiting a return, forgotten (drafts and documents
/// being edited that were not touched for a long time). A project without documents offers a first one instead.
/// </summary>
public sealed partial class ProjectHomePaneViewModel : PaneViewModel
{
    public const string PaneId = "projecthome";
    private const int RecentCount = 6;
    private const int ListCount = 8;

    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly FolderTreePaneViewModel _folders;
    private readonly DocumentListPaneViewModel _list;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileShown;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _isActive;
    private int _version;

    public ProjectHomePaneViewModel(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, FolderTreePaneViewModel folders,
        DocumentListPaneViewModel list, IReadOnlyList<PaneViewModel> hiddenWhileShown)
        : base(PaneId, Loc.T("projectHome.title"), order: 11, width: null, minWidth: 560)
    {
        _workspace = workspace;
        _navigation = navigation;
        _folders = folders;
        _list = list;
        _hiddenWhileShown = hiddenWhileShown;
        IsVisible = false;

        _folders.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FolderTreePaneViewModel.SelectedNode))
            {
                Update();
            }
        };
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                Update();
            }
        };
        _workspace.Changed += (_, _) => PostToUi(Update);
        _workspace.DocumentsChanged += (_, _) => PostToUi(() =>
        {
            if (_isActive)
            {
                _ = LoadAsync();
            }
        });
    }

    /// <summary>The actions of the main form; set when the layout is made.</summary>
    public ContentCommands? Commands { get; set; }

    public string NewDocumentLabel { get; } = Loc.T("main.newDocument");
    public string PropertiesLabel { get; } = Loc.T("menu.projectProperties");
    public string MaintenanceLabel { get; } = Loc.T("menu.maintenance");
    public string EmptyTitle { get; } = Loc.T("projectHome.emptyTitle");
    public string EmptyText { get; } = Loc.T("projectHome.emptyText");
    public string AiHint { get; } = Loc.T("projectHome.aiHint");

    [ObservableProperty]
    private string _projectName = string.Empty;

    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>The project is switched on: only then it can be cleaned up (like the entry of the tree's menu).</summary>
    [ObservableProperty]
    private bool _canMaintain;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent))]
    private bool _isEmpty;

    public bool ShowContent => !IsEmpty;

    public ObservableCollection<ProjectNumberTile> Tiles { get; } = [];

    /// <summary>The lists that have something to show, in this order: flagged, awaiting a return, forgotten, changed lately.</summary>
    public ObservableCollection<ProjectDocumentGroup> Groups { get; } = [];

    /// <summary>The page is shown while the project's own node is chosen in the workbench.</summary>
    private void Update()
    {
        var active = _navigation.SelectedSection == Navigation.MainSection.Projects && _folders.SelectedNode is { Kind: FolderNodeKind.Project };
        if (active == _isActive)
        {
            if (active)
            {
                _ = LoadAsync(); // another project
            }

            return;
        }

        _isActive = active;
        if (active)
        {
            PageHiding.Hide(this, _hiddenWhileShown);
            IsVisible = true;
            _ = LoadAsync();
        }
        else
        {
            IsVisible = false;
            PageHiding.Restore(this, _hiddenWhileShown);
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_version;
        if (_workspace.Current is not { } session || _folders.SelectedNode is not { Kind: FolderNodeKind.Project } node)
        {
            return;
        }

        IReadOnlyList<Document> documents;
        try
        {
            documents = (await session.ProjectDocuments.LoadAllAsync()).Documents.ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            documents = [];
        }

        if (version != _version)
        {
            return;
        }

        Sniplake.Core.Storage.ProjectInfo? info = null;
        try
        {
            info = await session.ProjectInfos.GetAsync(node.ProjectName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // without its properties the project uses every status
        }

        if (version != _version)
        {
            return;
        }

        var project = ProjectDocumentCounts.DocumentsOf(documents, node.Path).ToList();
        ProjectName = node.Title;
        CanMaintain = node.ShowDisable;
        IsEmpty = project.Count == 0;
        var obsolete = project.Count(d => DocumentStatusField.Get(d) == DocumentStatus.Obsolete);
        Summary = Loc.F("projectHome.summary", project.Count - obsolete);

        var now = DateTime.Now;
        Tiles.Clear();
        Tiles.Add(new ProjectNumberTile(Loc.T("workbenchHome.documents"), Loc.T("projectHome.hint.documents"), (project.Count - obsolete).ToString(), TileColor.Neutral));
        Tiles.Add(new ProjectNumberTile(Loc.T("workbenchHome.inProgress"), Loc.T("projectHome.hint.inProgress"), ProjectOverview.Progress(project).InProgress.ToString(), TileColor.Editing));
        if (ProjectStatuses.IsEnabled(info, DocumentStatus.Out)) // a project that does not hand documents off has nothing to await
        {
            Tiles.Add(new ProjectNumberTile(Loc.T("workbenchHome.awaiting"), Loc.T("projectHome.hint.awaiting"), ProjectOverview.AwaitingReturn(project, now).Count.ToString(), TileColor.Out));
        }

        if (obsolete > 0 || ProjectStatuses.IsEnabled(info, DocumentStatus.Obsolete)) // the outdated ones are counted apart from the rest
        {
            Tiles.Add(new ProjectNumberTile(Loc.T("workbenchHome.obsolete"), Loc.T("projectHome.hint.obsolete"), obsolete.ToString(), TileColor.Obsolete));
        }

        Groups.Clear();
        AddGroup(Loc.T("main.flagged"), "flag", node.Path,
            project.Where(d => d.Flagged)
                .OrderBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(d => (Document: d, Status: DocumentStatusField.Label(DocumentStatusField.Get(d)),
                    Detail: (d.Updated ?? d.Created)?.ToLocalTime().ToString("d") ?? string.Empty)));
        AddGroup(Loc.T("overview.awaiting"), "arrow-undo", node.Path,
            ProjectOverview.AwaitingReturn(project, now).Take(ListCount)
                .Select(a => (a.Document, Status: OutLabel(a.Document), Detail: a.DaysOut is { } days ? Loc.F("overview.waiting", days) : string.Empty)));
        AddGroup(Loc.T("overview.forgotten"), "warning", node.Path,
            ProjectOverview.Forgotten(project, now, DocumentStatusField.DefaultStaleDays).Take(ListCount)
                .Select(d => (Document: d, Status: DocumentStatusField.Label(DocumentStatusField.Get(d)),
                    Detail: DocumentStatusField.StaleDays(d, now, DocumentStatusField.DefaultStaleDays) is { } days ? Loc.F("status.stale", days) : string.Empty)));
        AddGroup(Loc.T("overview.recent"), "history", node.Path,
            ProjectOverview.RecentlyChanged(project, RecentCount)
                .Select(d => (Document: d, Status: DocumentStatusField.Label(DocumentStatusField.Get(d)),
                    Detail: (d.Updated ?? d.Created)?.ToLocalTime().ToString("d") ?? string.Empty)));
    }

    private static string OutLabel(Document document) =>
        DocumentStatusField.GetOutFor(document) is { } purpose ? Loc.F("status.out.forFormat", purpose) : DocumentStatusField.Label(DocumentStatus.Out);

    private void AddGroup(string title, string icon, string project, IEnumerable<(Document Document, string Status, string Detail)> documents)
    {
        var rows = documents
            .Select(x => new ProjectDocumentRow(
                x.Document.RelativePath ?? string.Empty,
                x.Document.FolderPath,
                x.Document.Title,
                PlaceOf(x.Document, project),
                x.Status,
                x.Detail))
            .ToList();
        if (rows.Count > 0)
        {
            Groups.Add(new ProjectDocumentGroup(title, icon, rows));
        }
    }

    /// <summary>Where the document lies in the project: "General" for the project's own folder, otherwise the folders below it.</summary>
    private static string PlaceOf(Document document, string project)
    {
        var rest = ProjectOverview.RelativeFolder(document.FolderPath, project);
        return rest.Length == 0 ? Loc.T("unsorted.node") : rest.Replace("/", " › ");
    }

    [RelayCommand]
    private Task Properties() => Commands?.ProjectPropertiesAsync() ?? Task.CompletedTask;

    [RelayCommand]
    private Task Maintenance() => Commands?.ProjectMaintenanceAsync() ?? Task.CompletedTask;

    [RelayCommand]
    private Task NewDocument() => Commands?.NewDocumentAsync() ?? Task.CompletedTask;

    /// <summary>Goes to the document: the folder it lies in is chosen in the tree and the document in its list (which opens it in the editor).</summary>
    [RelayCommand]
    private async Task OpenDocument(ProjectDocumentRow? row)
    {
        if (row is null || row.Path.Length == 0)
        {
            return;
        }

        _folders.SelectDocumentFolder(row.FolderPath);
        await _list.RefreshAsync();
        if (FindItem(row.Path) is null && _list.StatusFilter.Length > 0)
        {
            _list.StatusFilter = string.Empty; // the filter of the list must not hide the document that was asked for
            await _list.RefreshAsync();
        }

        _list.SelectedItem = FindItem(row.Path);
    }

    private DocumentItem? FindItem(string path) => _list.Items.FirstOrDefault(item => item.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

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
