using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.ViewModels.Actions;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Projects;

/// <summary>One project in the list of the Projects page; the numbers are empty for a project that is switched off.</summary>
public sealed record ProjectRow(string Path, string Title, bool IsDisabled, string Documents, string InProgress, string Awaiting, string Obsolete, string LastChange);

/// <summary>
/// The page of the workbench: it takes the place of the list and the editor while the "Projects" node is chosen or nothing is chosen
/// in the tree yet (that node lists nothing itself, documents live inside projects). Lists the projects with how many documents they hold, how many are in progress, how many
/// await a return and when one changed last; a click goes to the project. Without projects it offers to make the first one.
/// </summary>
public sealed partial class WorkbenchHomePaneViewModel : PaneViewModel
{
    public const string PaneId = "workbenchhome";

    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly FolderTreePaneViewModel _folders;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileShown;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _isActive;
    private int _version;

    public WorkbenchHomePaneViewModel(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, FolderTreePaneViewModel folders, IReadOnlyList<PaneViewModel> hiddenWhileShown)
        : base(PaneId, Loc.T("common.projects"), order: 12, width: null, minWidth: 560)
    {
        _workspace = workspace;
        _navigation = navigation;
        _folders = folders;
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
        // The tree is rebuilt after a project is made, renamed or removed: the list follows.
        _folders.Roots.CollectionChanged += (_, _) => PostToUi(() =>
        {
            if (_isActive)
            {
                _ = LoadAsync();
            }
        });
    }

    /// <summary>The actions of the main form; set when the layout is made.</summary>
    public ContentCommands? Commands { get; set; }

    public string TitleLabel { get; } = Loc.T("common.projects");
    public string NewProjectLabel { get; } = Loc.T("menu.newProject");
    public string AddExistingLabel { get; } = Loc.T("project.addExisting");
    public string EmptyText { get; } = Loc.T("start.projects.empty");
    public string ProjectHeader { get; } = Loc.T("workbenchHome.project");
    public string DocumentsHeader { get; } = Loc.T("workbenchHome.documents");
    public string InProgressHeader { get; } = Loc.T("workbenchHome.inProgress");
    public string AwaitingHeader { get; } = Loc.T("workbenchHome.awaiting");
    public string ObsoleteHeader { get; } = Loc.T("workbenchHome.obsolete");
    public string LastChangeHeader { get; } = Loc.T("workbenchHome.lastChange");

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProjects))]
    private bool _isEmpty;

    public bool HasProjects => !IsEmpty;

    public ObservableCollection<ProjectRow> Projects { get; } = [];

    /// <summary>The page is shown while the "Projects" node is chosen in the workbench.</summary>
    private void Update()
    {
        var active = _navigation.SelectedSection == MainSection.Projects && (_folders.SelectedNode is null or { Kind: FolderNodeKind.ProjectsRoot });
        if (active == _isActive)
        {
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
        if (_workspace.Current is not { } session || _folders.Roots.FirstOrDefault(node => node.IsProjectsRoot) is not { } root)
        {
            return; // the tree is not built yet: the list is made when it is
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

        var now = DateTime.Now;
        var projects = root.Children.Where(child => child.Kind == FolderNodeKind.Project).ToList();
        Projects.Clear();
        foreach (var project in projects)
        {
            if (project.IsDisabled)
            {
                Projects.Add(new ProjectRow(project.Path, project.DisplayTitle, true, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty));
                continue;
            }

            var own = ProjectDocumentCounts.DocumentsOf(documents, project.Path).ToList();
            var changed = own.Select(d => d.Updated ?? d.Created).Where(date => date is not null).Max();
            Projects.Add(new ProjectRow(
                project.Path,
                project.Title,
                false,
                own.Count(d => DocumentStatusField.Get(d) != DocumentStatus.Obsolete).ToString(), // the obsolete ones have a column of their own
                ProjectOverview.Progress(own).InProgress.ToString(),
                ProjectOverview.AwaitingReturn(own, now).Count.ToString(),
                own.Count(d => DocumentStatusField.Get(d) == DocumentStatus.Obsolete).ToString(),
                changed?.ToLocalTime().ToString("d") ?? string.Empty));
        }

        IsEmpty = Projects.Count == 0;
        Summary = Loc.F("workbenchHome.summary", Projects.Count);
    }

    [RelayCommand]
    private Task NewProject() => Commands?.NewRootAsync() ?? Task.CompletedTask;

    [RelayCommand]
    private Task AddExisting() => Commands?.AddExistingProjectAsync() ?? Task.CompletedTask;

    /// <summary>Goes to the project: its node is chosen in the tree.</summary>
    [RelayCommand]
    private void OpenProject(ProjectRow? row)
    {
        if (row is not null)
        {
            _folders.Select(row.Path);
        }
    }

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
