using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class McpProjectFocusTests
{
    private sealed class FakeSettings : ISettingsService
    {
        public AppSettings Current { get; } = new()
        {
            Workspaces = [new Workspace("Test", @"C:\root")],
            ActiveWorkspace = "Test",
        };

        public int Saves { get; private set; }

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Set_and_remove_the_lock_in_the_active_workspace()
    {
        var settings = new FakeSettings();
        var focus = new McpProjectFocus(settings);
        var raised = 0;
        focus.Changed += (_, _) => raised++;

        await focus.SetAsync("CRM");
        Assert.Equal("CRM", focus.Current);
        Assert.Equal("CRM", settings.Current.Workspaces[0].McpFocusedProject);

        await focus.SetAsync(null);
        Assert.Equal(string.Empty, focus.Current);
        Assert.Equal(2, raised);
    }

    [Fact]
    public async Task The_lock_follows_a_renamed_project_and_goes_with_a_deleted_one()
    {
        var settings = new FakeSettings();
        var focus = new McpProjectFocus(settings);
        await focus.SetAsync("CRM");

        await focus.RenamedAsync("Other", "X");
        Assert.Equal("CRM", focus.Current);

        await focus.RenamedAsync("crm", "Novi");
        Assert.Equal("Novi", focus.Current);

        await focus.DeletedAsync("Drugi");
        Assert.Equal("Novi", focus.Current);
        await focus.DeletedAsync("NOVI");
        Assert.Equal(string.Empty, focus.Current);
    }

    [Fact]
    public async Task Narrowing_without_a_lock_locks_the_project_of_the_path_first()
    {
        var settings = new FakeSettings();
        var focus = new McpProjectFocus(settings);

        await focus.SetScopeAsync("CRM", FocusKind.Folder); // a project itself is not a narrowing
        Assert.Equal(string.Empty, focus.Current);

        await focus.SetScopeAsync("CRM/Plans/Payment", FocusKind.Folder);
        Assert.Equal("CRM", focus.Current);
        Assert.Equal("Plans/Payment", focus.Scope);
        Assert.Equal("CRM", settings.Current.Workspaces[0].McpFocusedProject);
    }

    [Fact]
    public async Task The_scope_is_cleared_with_the_lock_and_stays_inside_the_locked_project()
    {
        var settings = new FakeSettings();
        var focus = new McpProjectFocus(settings);

        await focus.SetAsync("CRM");
        await focus.SetScopeAsync("crm/Plans/Payment", FocusKind.Folder);
        Assert.Equal("Plans/Payment", focus.Scope);
        Assert.Equal("Plans/Payment", settings.Current.Workspaces[0].McpFocusedScope);
        Assert.Equal("CRM/Plans/Payment", focus.ScopeFullPath);

        await focus.SetScopeAsync("Other/Plans", FocusKind.Folder); // another project: not a scope of the locked one
        Assert.Equal(string.Empty, focus.Scope);

        await focus.SetScopeAsync("CRM/Plans", FocusKind.Folder);
        await focus.SetAsync("Other");
        Assert.Equal(string.Empty, focus.Scope);
    }

    [Fact]
    public async Task The_scope_follows_a_renamed_or_moved_folder_and_goes_with_a_deleted_one()
    {
        var settings = new FakeSettings();
        var focus = new McpProjectFocus(settings);
        await focus.SetAsync("CRM");
        await focus.SetScopeAsync("CRM/Plans/Payment/x.md", FocusKind.Document);

        await focus.RenamedAsync("CRM/Analyses", "CRM/Other"); // unrelated
        Assert.Equal("Plans/Payment/x.md", focus.Scope);

        await focus.RenamedAsync("CRM/Plans", "CRM/Plan"); // a folder above the scope
        Assert.Equal("Plan/Payment/x.md", focus.Scope);

        await focus.RenamedAsync("CRM/Plan/Payment", "CRM/Archive/Payment"); // moved inside the project
        Assert.Equal("Archive/Payment/x.md", focus.Scope);

        await focus.RenamedAsync("CRM/Archive", "Other/Archive"); // moved out of the project
        Assert.Equal(string.Empty, focus.Scope);
        Assert.Equal("CRM", focus.Current);

        await focus.SetScopeAsync("CRM/Plans", FocusKind.Folder);
        await focus.RenamedAsync("CRM", "Novi"); // the project itself: the narrowing stays
        Assert.Equal("Novi", focus.Current);
        Assert.Equal("Plans", focus.Scope);

        await focus.DeletedAsync("Novi/Plans");
        Assert.Equal(string.Empty, focus.Scope);
        Assert.Equal("Novi", focus.Current);

        await focus.SetScopeAsync("Novi/Plans", FocusKind.Folder);
        await focus.DeletedAsync("Novi");
        Assert.Equal(string.Empty, focus.Current);
        Assert.Equal(string.Empty, focus.Scope);
    }

    [Fact]
    public async Task Pointing_a_workspace_at_another_folder_removes_the_lock()
    {
        var settings = new FakeSettings();
        settings.Current.Workspaces[0].McpFocusedProject = "CRM";

        WorkspaceCatalog.Update(settings.Current, settings.Current.Workspaces[0], "Test", @"C:\drugi");

        Assert.Equal(string.Empty, settings.Current.Workspaces[0].McpFocusedProject);
        await Task.CompletedTask;
    }
}
