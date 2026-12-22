using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;

namespace Sniplake.ViewModels.Layout;

/// <summary>One line of the focus menu: a project (the current one is ticked), or the command that widens or removes the focus.</summary>
public sealed record FocusMenuEntry(string Title, IRelayCommand Command, bool IsCommand);

/// <summary>
/// The right end of the status bar at the bottom of the window: the mark that AI access is on, the workspace and the AI focus (the project the assistants are locked to and what it is narrowed to), which is also a menu to
/// change it. Narrowing to a folder or document is still done in the tree and the list.
/// </summary>
public sealed partial class StatusBarViewModel : ObservableObject
{
    private readonly WorkspaceContext _workspace;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private McpProjectFocus? _watched;
    private IReadOnlyList<string> _projects = [];

    public StatusBarViewModel(WorkspaceContext workspace)
    {
        _workspace = workspace;
        _workspace.Changed += (_, _) => OnWorkspaceChanged();
        _workspace.DocumentsChanged += (_, _) => _ = ReadProjectsAsync();
    }

    public string WorkspaceTip { get; } = Loc.T("workspaces.chipTip");

    public string AiTip { get; } = Loc.T("mcp.badgeTip");

    public string FocusTip { get; } = Loc.T("statusBar.focusTip");

    public string FocusMenuTitle { get; } = Loc.T("statusBar.focusMenuTitle");

    [ObservableProperty]
    private string _workspaceName = string.Empty;

    /// <summary>AI access is on for the open workspace.</summary>
    [ObservableProperty]
    private bool _aiEnabled;

    /// <summary>The locked project; "No AI focus" while there is none.</summary>
    [ObservableProperty]
    private string _focusText = Loc.T("statusBar.focusNone");

    [ObservableProperty]
    private bool _hasFocus;

    /// <summary>What the focus is narrowed to inside the project (a folder or document path), or empty.</summary>
    [ObservableProperty]
    private string _scopeText = string.Empty;

    [ObservableProperty]
    private bool _hasScope;

    public ObservableCollection<FocusMenuEntry> FocusMenu { get; } = [];

    private async Task SetFocusAsync(string? project)
    {
        if (_workspace.Current?.Focus is { } focus)
        {
            await focus.SetAsync(project);
            _workspace.NotifyDocumentsChanged(); // the tree shows the new mark
        }
    }

    private async Task WidenAsync()
    {
        if (_workspace.Current?.Focus is { } focus)
        {
            await focus.SetScopeAsync(null, FocusKind.Folder);
            _workspace.NotifyDocumentsChanged();
        }
    }

    private void OnWorkspaceChanged()
    {
        if (_watched is not null)
        {
            _watched.Changed -= OnFocusChanged;
        }

        _watched = _workspace.Current?.Focus;
        if (_watched is not null)
        {
            _watched.Changed += OnFocusChanged;
        }

        _ = ReadProjectsAsync();
    }

    private void OnFocusChanged(object? sender, EventArgs e) => Post(Apply);

    private async Task ReadProjectsAsync()
    {
        var projects = new List<string>();
        if (_workspace.Current is { } session)
        {
            try
            {
                // The focus is a copy of the settings that only fills when read, so read it here (the tree does the same before it uses it).
                if (session.Focus is { } focus)
                {
                    await focus.LoadAsync();
                }

                projects.AddRange((await session.ProjectFolders.ListAsync()).Where(path => !path.Contains('/')).Order(StringComparer.CurrentCultureIgnoreCase));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The menu then offers no projects (and the focus shows as it was).
            }
        }

        Post(() =>
        {
            _projects = projects;
            Apply();
        });
    }

    private void Post(Action action)
    {
        if (_context is null)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }

    private void Apply()
    {
        if (_workspace.Current is not { } session)
        {
            return;
        }

        var access = McpAccessInfo.From(session.Settings);
        WorkspaceName = access.Workspace;
        AiEnabled = access.Enabled;

        var project = session.Focus?.Current ?? string.Empty;
        var scope = session.Focus?.Scope ?? string.Empty;
        HasFocus = project.Length > 0;
        FocusText = HasFocus ? project : Loc.T("statusBar.focusNone");
        HasScope = HasFocus && scope.Length > 0;
        ScopeText = HasScope ? string.Join(" › ", scope.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)) : string.Empty;

        FocusMenu.Clear();
        if (HasScope)
        {
            FocusMenu.Add(new FocusMenuEntry(Loc.T("statusBar.focusWiden"), new AsyncRelayCommand(WidenAsync), true));
        }

        if (HasFocus)
        {
            FocusMenu.Add(new FocusMenuEntry(Loc.T("statusBar.focusRemove"), new AsyncRelayCommand(() => SetFocusAsync(null)), true));
        }

        foreach (var name in _projects)
        {
            var current = name.Equals(project, StringComparison.OrdinalIgnoreCase);
            var off = session.Paths.Locations.IsDisabled(name);
            // A switched-off project is listed but cannot be chosen (its button is disabled while the command cannot run).
            FocusMenu.Add(new FocusMenuEntry(
                (current ? "✓  " : "     ") + name + (off ? $" ({Loc.T("tree.projectOff")})" : string.Empty),
                new AsyncRelayCommand(() => SetFocusAsync(name), () => !off),
                false));
        }
    }
}
