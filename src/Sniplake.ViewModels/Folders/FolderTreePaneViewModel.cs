using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Folders;

/// <summary>The folder tree: the projects of the workbench, depending on the section chosen in the navigation.</summary>
public sealed partial class FolderTreePaneViewModel : PaneViewModel
{
    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private int _version;

    private string _countStatusFilter = StatusFilters.NotClosed;
    private bool _countOnlyFlagged;

    /// <summary>
    /// The counts beside the folders follow the filter of the document list (its status filter and "only flagged"); the counts are
    /// recounted in place when the filter changes. The counts of "Out for" and of the recycle bin do not follow it (their lists ignore it too).
    /// </summary>
    public void SetCountFilter(string statusFilter, bool onlyFlagged)
    {
        if (_countStatusFilter == statusFilter && _countOnlyFlagged == onlyFlagged)
        {
            return;
        }

        _countStatusFilter = statusFilter;
        _countOnlyFlagged = onlyFlagged;
        Recount();
    }

    private IReadOnlyList<Document> _documents = [];

    /// <summary>Counts again from the documents read last, in place: the tree is not rebuilt, so nothing flickers and the choice stays.</summary>
    private void Recount()
    {
        foreach (var node in AllNodes().Where(node => node.Kind is FolderNodeKind.Project or FolderNodeKind.Folder or FolderNodeKind.Unsorted))
        {
            node.DocumentCount = _documents.Count(document => document.FolderPath.Equals(node.Path, StringComparison.OrdinalIgnoreCase) && Counted(document));
        }
    }

    private bool Counted(Document document) =>
        (!_countOnlyFlagged || document.Flagged)
        && StatusFilters.Matches(_countStatusFilter, DocumentStatusField.Get(document), DocumentStatusField.GetExpectReturn(document));

    public FolderTreePaneViewModel(WorkspaceContext workspace, NavigationPaneViewModel navigation)
        : base(MainLayout.Folders, Loc.T("layout.folders"), order: 1, width: 260, minWidth: 180)
    {
        _workspace = workspace;
        _navigation = navigation;
        _workspace.Changed += (_, _) => _ = RefreshAsync();
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                OnPropertyChanged(nameof(NewDocumentLabel));
                _ = RefreshAsync();
            }
        };
    }

    public ObservableCollection<FolderNode> Roots { get; } = [];

    /// <summary>
    /// The project the AI (MCP) server is locked to, shown on its own above the other projects (empty when none is locked or its
    /// folder is gone). Like <see cref="Roots"/>, one folder chosen in either tree is <see cref="SelectedNode"/>.
    /// </summary>
    public ObservableCollection<FolderNode> FocusRoots { get; } = [];

    public bool HasFocusRoot => FocusRoots.Count > 0;

    public string FocusedProjectLabel { get; } = Loc.T("tree.focusedProject").ToUpperInvariant();

    /// <summary>The actions of the context menu and the buttons; set when the layout is made.</summary>
    public Sniplake.ViewModels.Actions.ContentCommands? Commands { get; set; }

    public string RefreshLabel { get; } = Loc.T("tree.refresh");

    public string CollapseAllLabel { get; } = Loc.T("tree.collapseAll");

    public string DashboardLabel { get; } = Loc.T("tree.dashboard");

    public string NewDocumentLabel => Loc.T("menu.newDocumentItem");

    public string NewFolderLabel { get; } = Loc.T("menu.newFolderItem");

    public string NewProjectLabel { get; } = Loc.T("menu.newProjectItem");

    public string ExistingProjectLabel { get; } = Loc.T("menu.existingProjectItem");

    public string RenameLabel { get; } = Loc.T("common.rename");

    public string ProjectPropertiesLabel { get; } = Loc.T("menu.projectProperties");

    public string FolderPropertiesLabel { get; } = Loc.T("menu.projectProperties");

    public string ProjectMaintenanceLabel { get; } = Loc.T("menu.maintenance");

    public string RemoveFromWorkspaceLabel { get; } = Loc.T("project.removeFromWorkspace");
    public string DisableProjectLabel { get; } = Loc.T("project.disable");
    public string EnableProjectLabel { get; } = Loc.T("project.enable");

    public string SetFocusLabel { get; } = Loc.T("menu.setMcpFocus").TrimEnd('…');

    public string RemoveFocusLabel { get; } = Loc.T("menu.removeMcpFocus");

    public string SetScopeLabel { get; } = Loc.T("menu.setMcpScope");

    public string RemoveScopeLabel { get; } = Loc.T("menu.removeMcpScope");

    public string FocusTip { get; } = Loc.T("menu.mcpFocusTip");

    public string ScopeTip { get; } = Loc.T("menu.mcpScopeTip");

    public string AiScopeLabel { get; } = Loc.T("tree.aiScope");

    public string MoveLabel { get; } = Loc.T("menu.moveFolder");

    public string DeleteLabel { get; } = Loc.T("common.delete");

    [ObservableProperty]
    private FolderNode? _selectedNode;

    // The paths of the folders that are open, kept while the other sections are shown (they have no folders) and across refreshes.
    private HashSet<string>? _expanded;
    private bool _rebuilding;

    private void OnNodeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_rebuilding && e.PropertyName == nameof(FolderNode.IsExpanded) && sender is FolderNode node && _expanded is not null)
        {
            if (node.IsExpanded)
            {
                _expanded.Add(node.Key);
            }
            else
            {
                _expanded.Remove(node.Key);
            }
        }
    }

    // The folder chosen last: the other sections have no folders, so coming back to the workbench chooses it again.
    private string? _lastPath;

    partial void OnSelectedNodeChanged(FolderNode? value)
    {
        if (value is not null)
        {
            _lastPath = value.Key;
        }
    }

    /// <summary>Chooses the "Projects" node, whose page is the dashboard.</summary>
    [RelayCommand]
    private void ShowDashboard()
    {
        if (Roots.FirstOrDefault(node => node.IsProjectsRoot) is { } root)
        {
            SelectedNode = root;
        }
    }

    /// <summary>Closes every node of the tree, the projects too (what is open is remembered like any other change).</summary>
    [RelayCommand]
    private void CollapseAll()
    {
        foreach (var node in AllNodes())
        {
            node.IsExpanded = false;
        }
    }

    [RelayCommand]
    private Task Refresh() => RefreshAsync();

    /// <summary>Reads the folders of the current section again. Several calls in a row: only the last one's result is shown.</summary>
    public async Task RefreshAsync()
    {
        var version = ++_version;
        var session = _workspace.Current;
        var (focusRoots, roots, documents) = session is null ? ([], [], []) : await LoadAsync(session, _navigation.SelectedSection, Counted);
        if (version != _version)
        {
            return;
        }

        _documents = documents;
        var selected = SelectedNode?.Key ?? (roots.Count > 0 ? _lastPath : null);
        _rebuilding = true; // the view collapses and expands nodes while they are removed and added: that is not the person's doing
        try
        {
            FocusRoots.Clear();
            foreach (var root in focusRoots)
            {
                FocusRoots.Add(root);
            }

            OnPropertyChanged(nameof(HasFocusRoot));
            Roots.Clear();
            foreach (var root in roots)
            {
                Roots.Add(root);
            }

            // The folders opened before are opened again; the first time only the roots are.
            if (_expanded is null && focusRoots.Count + roots.Count > 0)
            {
                _expanded = focusRoots.Concat(roots).Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            foreach (var node in Flatten(focusRoots.Concat(roots)))
            {
                node.IsExpanded = _expanded?.Contains(node.Key) ?? false;
                node.PropertyChanged += OnNodeChanged;
            }
        }
        finally
        {
            _rebuilding = false;
        }

        SelectedNode = selected is null ? null : Find(FocusRoots.Concat(Roots), selected);
    }

    /// <summary>Opens the project's node (its first level shows) the next time the tree is built; also now, if the node is there.</summary>
    public void ExpandProject(string path)
    {
        _expanded?.Add(path);
        if (Find(FocusRoots.Concat(Roots).ToList(), path) is { } node)
        {
            node.IsExpanded = true;
        }
    }

    /// <summary>Chooses the folder with this path (opening the folders above it); nothing is chosen when there is none.</summary>
    public void Select(string path)
    {
        var segments = path.Split('/');
        var all = FocusRoots.Concat(Roots).ToList();
        for (var depth = 1; depth < segments.Length; depth++)
        {
            if (Find(all, string.Join('/', segments.Take(depth))) is { } ancestor)
            {
                ancestor.IsExpanded = true;
            }
        }

        SelectedNode = Find(all, path);
    }

    /// <summary>
    /// Chooses the node that lists the documents of this folder: the folder itself, or "General" for a project's own folder (the
    /// project node lists nothing). The project is chosen when it has no "General" yet.
    /// </summary>
    public void SelectDocumentFolder(string folderPath)
    {
        if (Find(FocusRoots.Concat(Roots).ToList(), folderPath) is { Kind: FolderNodeKind.Project } project
            && project.Children.FirstOrDefault(child => child.Kind == FolderNodeKind.Unsorted) is { } general)
        {
            project.IsExpanded = true;
            SelectedNode = general;
            return;
        }

        Select(folderPath);
    }

    /// <summary>The folders of the tree below (and including) the nodes, flattened, parents first.</summary>
    public IEnumerable<FolderNode> AllNodes() => Flatten(FocusRoots.Concat(Roots));

    private static IEnumerable<FolderNode> Flatten(IEnumerable<FolderNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static async Task<(IReadOnlyList<FolderNode> Focus, IReadOnlyList<FolderNode> Roots, IReadOnlyList<Document> Documents)> LoadAsync(WorkspaceSession session, MainSection section, Func<Document, bool> counted)
    {
        try
        {
            switch (section)
            {
                case MainSection.Projects:
                    var folders = await session.ProjectFolders.ListAsync();
                    var projectTree = FolderTreeBuilder.BuildProjects(folders);
                    foreach (var project in projectTree.Where(p => session.Paths.Locations.IsExternal(p.Path)))
                    {
                        project.IsExternal = true;
                    }

                    foreach (var project in projectTree.Where(p => session.Paths.Locations.IsDisabled(p.Path)))
                    {
                        project.IsDisabled = true;
                    }

                    var folderInfos = await session.FolderInfos.GetAllAsync(folders);
                    foreach (var node in Flatten(projectTree).Where(n => n.Kind == FolderNodeKind.Folder))
                    {
                        node.Info = folderInfos.GetValueOrDefault(node.Path);
                    }

                    var projectDocuments = (await session.ProjectDocuments.LoadAllAsync()).Documents;
                    FolderTreeBuilder.CountDocuments(projectTree, projectDocuments, counted);
                    IReadOnlyList<FolderNode> focusTree = [];
                    if (session.Focus is { } focus)
                    {
                        await focus.LoadAsync();
                        FolderTreeBuilder.ApplyFocus(projectTree, focus.Current, focus.ScopeFullPath);
                        // The locked project leaves the list and is shown above it, as in the Windows app.
                        focusTree = projectTree.Where(p => p.IsMcpFocus).ToList();
                        projectTree = projectTree.Where(p => !p.IsMcpFocus).ToList();
                    }

                    FolderTreeBuilder.AddVirtualNodes(focusTree.Concat(projectTree), projectDocuments, counted);
                    await AddBinNodesAsync(session, focusTree.Concat(projectTree));

                    return (focusTree, FolderTreeBuilder.WithProjectsRoot(projectTree, others: focusTree.Count > 0), projectDocuments);
                default:
                    return ([], [], []);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ([], [], []);
        }
    }

    /// <summary>The recycle bin node at the bottom of a project: only while the bin is on and holds something.</summary>
    private static async Task AddBinNodesAsync(WorkspaceSession session, IEnumerable<FolderNode> projects)
    {
        foreach (var project in projects.Where(p => p is { IsProject: true, IsDisabled: false }))
        {
            var info = await session.ProjectInfos.GetAsync(project.Path);
            var count = info.RecycleBinEnabled ? session.Bin.Count(project.Path) : 0;
            if (count > 0)
            {
                project.Children.Add(new FolderNode(FolderNodeKind.Bin, Loc.T("bin.node"), project.Path) { DocumentCount = count });
            }
        }
    }

    private static FolderNode? Find(IEnumerable<FolderNode> nodes, string path)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Key, path, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            if (Find(node.Children, path) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
