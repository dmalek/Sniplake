using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Folders;

/// <summary>A folder (or the top of Projects) in the tree of the destination picker.</summary>
public sealed partial class DestinationNode : ObservableObject
{
    public DestinationNode(string title, string path, string icon, string? color = null)
    {
        Title = title;
        Path = path;
        Icon = icon;
        Color = color;
    }

    public string Title { get; }

    /// <summary>Path relative to projects/; empty for the top.</summary>
    public string Path { get; }

    public string Icon { get; }

    /// <summary>The colour (<c>#RRGGBB</c>) of a document type's folder; null for the others, which use the neutral colour.</summary>
    public string? Color { get; }

    public bool HasColor => Color is not null;

    public ObservableCollection<DestinationNode> Children { get; } = [];

    [ObservableProperty]
    private bool _isExpanded;
}

/// <summary>An entry of the rail of the destination picker: Projects, or the project the MCP server is locked to.</summary>
public sealed record RailEntry(string? Project = null)
{
    public bool IsFocusedProject => Project is not null;

    public string Title => Project ?? Loc.T("common.projects");

    public string Icon => Project is not null ? "box" : "box-multiple";

    public string Color => "#2F7CF6";
}

/// <summary>
/// Where a moved folder or document goes: a rail of entries (Projects, and the project the MCP server is focused on) and
/// the tree of folders of the chosen one, with the rules of <see cref="DestinationRules"/> (a document belongs in a folder of a
/// project, a folder cannot go into itself). It has its own tree and selection, independent of the main window.
/// </summary>
public sealed partial class DestinationPickerViewModel : ObservableObject
{
    private readonly WorkspaceSession _session;
    private readonly FolderDestination? _movingFolder;
    private readonly FolderDestination _initial;
    private IReadOnlyList<string> _projectPaths = [];
    private IReadOnlyDictionary<string, ProjectInfo> _projectInfos = new Dictionary<string, ProjectInfo>();
    private IReadOnlyDictionary<string, FolderInfo> _folderInfos = new Dictionary<string, FolderInfo>();
    private bool _building;

    /// <param name="summary">What is moved ("Folder: X"), shown above the tree.</param>
    /// <param name="initial">The folder the tree starts at (the top of the projects when empty).</param>
    /// <param name="movingFolder">Set when a folder is moved: it cannot be its own destination.</param>
    public DestinationPickerViewModel(
        WorkspaceSession session, string summary, FolderDestination initial, FolderDestination? movingFolder = null)
    {
        _session = session;
        Summary = summary;
        _initial = initial;
        _movingFolder = movingFolder;
    }

    public string Title { get; } = Loc.T("move.toFolderTitle");

    public string Summary { get; }

    public string ConfirmText { get; } = Loc.T("move.button");

    public string CancelText { get; } = Loc.T("common.cancel");

    public string RailLabel { get; } = Loc.T("move.rail");

    public string FoldersLabel { get; } = Loc.T("main.folders");

    public ObservableCollection<RailEntry> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Destination), nameof(Problem), nameof(CanAccept), nameof(ProblemText))]
    private RailEntry _selectedEntry = new();

    /// <summary>The single top of the selected entry, which holds its folders.</summary>
    public ObservableCollection<DestinationNode> Roots { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Destination), nameof(Problem), nameof(CanAccept), nameof(ProblemText))]
    private DestinationNode? _selectedNode;

    /// <summary>The folder selected in the tree, or null when nothing is selected.</summary>
    public FolderDestination? Destination => SelectedNode is { } node ? FolderDestination.Of(node.Path) : null;

    /// <summary>Why the selected folder cannot be chosen (<see cref="DestinationProblem.None"/> when it can or nothing is selected).</summary>
    public DestinationProblem Problem => Destination is { } destination
        ? _movingFolder is { } moving
            ? DestinationRules.CheckFolderMove(moving, destination)
            : DestinationRules.Check(destination)
        : DestinationProblem.None;

    public bool CanAccept => Destination is not null && Problem == DestinationProblem.None;

    /// <summary>The text shown for <see cref="Problem"/>, empty when there is none.</summary>
    public string ProblemText => Problem switch
    {
        DestinationProblem.ProjectNeeded => Loc.T("move.projectNeeded"),
        DestinationProblem.InsideItself => Loc.T("move.insideItself"),
        _ => string.Empty,
    };

    /// <summary>Loads the entries and their folders and selects the initial folder.</summary>
    public async Task InitializeAsync()
    {
        _projectPaths = await _session.ProjectFolders.ListAsync();
        var infos = new Dictionary<string, ProjectInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in _projectPaths.Where(path => !path.Contains('/')))
        {
            infos[project] = await _session.ProjectInfos.GetAsync(project);
        }

        _projectInfos = infos;
        _folderInfos = await _session.FolderInfos.GetAllAsync(_projectPaths);

        var focused = await FocusedProjectAsync();
        Entries.Clear();
        if (focused is not null)
        {
            Entries.Add(new RailEntry(focused));
        }

        Entries.Add(new RailEntry());

        // Without a known destination the start is the focused project, or else Projects (the most important entry).
        var start = _initial;
        var inFocused = focused is not null
                        && (start.FolderPath.Equals(focused, StringComparison.OrdinalIgnoreCase)
                            || start.FolderPath.StartsWith(focused + "/", StringComparison.OrdinalIgnoreCase));
        _building = true; // the tree is built once below, not by the change of the entry
        SelectedEntry = inFocused ? Entries[0] : Entries.First(entry => !entry.IsFocusedProject);
        _building = false;
        BuildTree();
        Select(start.FolderPath);
    }

    /// <summary>The project the MCP server is locked to, as it is named in the Projects folder; null when there is none or it is gone.</summary>
    private async Task<string?> FocusedProjectAsync()
    {
        if (_session.Focus is not { } focus)
        {
            return null;
        }

        await focus.LoadAsync();
        return focus.Current.Length > 0
            ? _projectPaths.FirstOrDefault(path => !path.Contains('/') && path.Equals(focus.Current, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    partial void OnSelectedEntryChanged(RailEntry value)
    {
        if (_building)
        {
            return;
        }

        BuildTree();
        Select(string.Empty); // the folders of the entries are unrelated; the top level of the new entry is the start
    }

    /// <summary>Selects the node of a folder path in the current tree (the top for an unknown or empty path), opening the folders above it.</summary>
    public void Select(string folderPath)
    {
        var path = DestinationRules.Normalize(folderPath);
        if (Roots.Count == 0)
        {
            SelectedNode = null;
            return;
        }

        var node = path.Length == 0 ? Roots[0] : Walk(Roots).FirstOrDefault(n => n.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? Roots[0];
        foreach (var ancestor in Walk(Roots).Where(n => n != node && (n.Path.Length == 0 || path.StartsWith(n.Path + "/", StringComparison.OrdinalIgnoreCase))))
        {
            ancestor.IsExpanded = true;
        }

        SelectedNode = node;
    }

    private void BuildTree()
    {
        Roots.Clear();
        var focused = SelectedEntry.Project;
        var paths = focused is null
            ? _projectPaths
            : _projectPaths.Where(p => p.Equals(focused, StringComparison.OrdinalIgnoreCase)
                                       || p.StartsWith(focused + "/", StringComparison.OrdinalIgnoreCase)).ToList();
        var projects = FolderTreeBuilder.BuildProjects(paths);
        var top = new DestinationNode(Loc.T("common.projects"), string.Empty, "box-multiple");
        foreach (var project in projects)
        {
            top.Children.Add(Convert(project));
        }

        // The focused project is the top of its tree: no Projects node above it.
        if (focused is not null && top.Children.Count > 0)
        {
            top = top.Children[0];
        }

        top.IsExpanded = true;
        Roots.Add(top);
        SelectedNode = null;
    }

    private DestinationNode Convert(FolderNode node)
    {
        // A plain folder shows the icon and colour its properties give it, as the folder tree does.
        node.Info = _folderInfos.GetValueOrDefault(node.Path);
        var result = new DestinationNode(node.Title, node.Path, node.Icon, node.CustomColor);
        foreach (var child in node.Children)
        {
            result.Children.Add(Convert(child));
        }

        return result;
    }

    private static IEnumerable<DestinationNode> Walk(IEnumerable<DestinationNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Walk(node.Children))
            {
                yield return child;
            }
        }
    }
}
