using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.ViewModels.Layout;

namespace Sniplake.ViewModels.Navigation;

/// <summary>The main menu on the left: the sections of the form, the tools and (at the bottom) workspaces, settings and the profile.</summary>
public sealed partial class NavigationPaneViewModel : PaneViewModel
{
    private const string Blue = "#2F7CF6";
    private const string Slate = "#64748B";

    private const double ExpandedWidth = 200;
    private const double ExpandedMinWidth = 150;
    private const double RailWidth = 56;

    private readonly WorkspaceContext? _workspace;
    private bool _loaded;
    private readonly SemaphoreSlim _saveGate = new(1, 1);

    public NavigationPaneViewModel(WorkspaceContext? workspace = null)
        : base(MainLayout.Navigation, Loc.T("layout.navigation"), order: 0, width: ExpandedWidth, minWidth: ExpandedMinWidth)
    {
        _workspace = workspace;
        if (workspace is not null)
        {
            workspace.Changed += (_, _) =>
            {
                LoadCompact();
                WatchUser(workspace.Current?.Author);
            };
        }

        PrimaryItems =
        [
            new(MainSection.Projects, Loc.T("common.workbench"), "layers", Blue),
            new(MainSection.Search, Loc.T("search.nav"), "search", Slate),
        ];
        ToolItems =
        [
            new(MainSection.Templates, Loc.T("common.templates"), "templates", Slate),
            new(MainSection.Actions, Loc.T("actions.menu"), "sparkle", Slate),
        ];
        FooterItems =
        [
            new(MainSection.Workspaces, Loc.T("workspaces.title"), "workspaces", Slate, isAction: true),
            new(MainSection.Settings, Loc.T("common.settings"), "settings", Slate, isAction: true),
            new(MainSection.User, Loc.T("user.tip"), "user", Slate, isAction: true),
        ];
        ToolsTitle = Loc.T("nav.tools");
        Select(MainSection.Projects);
    }

    private Core.Settings.CurrentUser? _watchedUser;

    /// <summary>The user entry shows the name of the person, or "Your profile" while there is none.</summary>
    private void WatchUser(Core.Settings.CurrentUser? user)
    {
        if (_watchedUser is not null)
        {
            _watchedUser.Changed -= OnUserChanged;
        }

        _watchedUser = user;
        if (user is not null)
        {
            user.Changed += OnUserChanged;
        }

        ShowUserName();
    }

    private void OnUserChanged(object? sender, EventArgs e) => ShowUserName();

    private void ShowUserName()
    {
        var item = FooterItems.First(i => i.Section == MainSection.User);
        item.Title = _watchedUser is { HasName: true } ? _watchedUser.Name : Loc.T("user.tip");
    }

    public ObservableCollection<NavigationItem> PrimaryItems { get; }

    public ObservableCollection<NavigationItem> ToolItems { get; }

    public ObservableCollection<NavigationItem> FooterItems { get; }

    public string ToolsTitle { get; }

    /// <summary>Only icons are shown (a rail); the full menu has the names too. Kept in the settings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFull), nameof(ToggleLabel), nameof(ToggleIcon))]
    private bool _isCompact;

    public bool IsFull => !IsCompact;

    public string ToggleLabel => Loc.T(IsCompact ? "nav.expand" : "nav.collapse");

    public string ToggleIcon => IsCompact ? "panelExpand" : "panelContract";

    partial void OnIsCompactChanged(bool value)
    {
        IsResizable = !value; // a rail has one width; set first so the host does not apply the saved splitter width to the rail
        Width = value ? RailWidth : ExpandedWidth;
        MinWidth = value ? RailWidth : ExpandedMinWidth;
        _ = SaveCompactAsync();
    }

    [RelayCommand]
    private void ToggleCompact() => IsCompact = !IsCompact;

    /// <summary>Takes the choice from the settings the first time a workspace is there (nothing is written back).</summary>
    private void LoadCompact()
    {
        if (_loaded || _workspace?.Current is not { } session)
        {
            return;
        }

        _loaded = true;
        IsCompact = session.Settings.NavigationCompact;
    }

    private async Task SaveCompactAsync()
    {
        if (!_loaded || _workspace?.Current?.SettingsService is not { } service)
        {
            return;
        }

        await _saveGate.WaitAsync();
        try
        {
            var settings = await service.LoadAsync();
            if (settings.NavigationCompact != IsCompact)
            {
                settings.NavigationCompact = IsCompact;
                await service.SaveAsync(settings);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It still applies for this run.
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>The section shown now; actions never become the selected section.</summary>
    [ObservableProperty]
    private MainSection _selectedSection;

    /// <summary>Raised when an action (workspaces, settings, profile) is clicked; the form opens the dialog.</summary>
    public event EventHandler<MainSection>? ActionRequested;

    /// <summary>Asks the form to open the dialog of an action, as if its item had been clicked (used by the File menu).</summary>
    public void RequestAction(MainSection section) => ActionRequested?.Invoke(this, section);

    [RelayCommand]
    private void Activate(NavigationItem item)
    {
        if (item.IsAction)
        {
            ActionRequested?.Invoke(this, item.Section);
            return;
        }

        Select(item.Section);
    }

    public void Select(MainSection section)
    {
        SelectedSection = section;
        foreach (var item in PrimaryItems.Concat(ToolItems))
        {
            item.IsSelected = item.Section == section;
        }
    }
}
