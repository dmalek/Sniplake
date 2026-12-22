using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class WorkspaceIdAndMcpTests
{
    private static AppSettings TwoWorkspaces()
    {
        var settings = new AppSettings
        {
            Workspaces = [new Workspace("Posao", @"C:\Posao"), new Workspace("Dom", @"C:\Dom")],
            ActiveWorkspace = "Posao",
        };
        WorkspaceCatalog.Normalize(settings);
        return settings;
    }

    // ---- Ids ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_new_workspace_gets_a_unique_id()
    {
        var a = new Workspace("A", @"C:\A");
        var b = new Workspace("B", @"C:\B");

        Assert.False(string.IsNullOrWhiteSpace(a.Id));
        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Normalize_gives_ids_to_workspaces_that_have_none_and_keeps_existing_ones()
    {
        var kept = new Workspace("Posao", @"C:\Posao") { Id = "abc123" };
        var settings = new AppSettings { Workspaces = [kept, new Workspace { Name = "Dom", Path = @"C:\Dom" }], ActiveWorkspace = "Posao" };

        WorkspaceCatalog.Normalize(settings);

        Assert.Equal("abc123", settings.Workspaces[0].Id);
        Assert.False(string.IsNullOrWhiteSpace(settings.Workspaces[1].Id));
        Assert.NotEqual("abc123", settings.Workspaces[1].Id);
    }

    [Fact]
    public void Normalize_makes_repeated_ids_unique_and_the_first_keeps_its_id()
    {
        var settings = new AppSettings
        {
            Workspaces = [new Workspace("A", @"C:\A") { Id = "same" }, new Workspace("B", @"C:\B") { Id = "same" }],
            ActiveWorkspace = "A",
        };

        WorkspaceCatalog.Normalize(settings);

        Assert.Equal("same", settings.Workspaces[0].Id);
        Assert.NotEqual("same", settings.Workspaces[1].Id);
    }

    [Fact]
    public void The_id_survives_renaming_and_the_active_name_follows()
    {
        var settings = TwoWorkspaces();
        var work = settings.Workspaces[0];
        var id = work.Id;

        WorkspaceCatalog.Update(settings, work, "Posao 2", @"C:\Posao");

        Assert.Equal(id, work.Id);
        Assert.Equal("Posao 2", settings.ActiveWorkspace);
        Assert.Equal(@"C:\Posao", settings.RootFolder);
    }

    [Fact]
    public async Task Ids_are_saved_and_read_back()
    {
        using var directory = new TempDirectory();
        var service = new SettingsService(Path.Combine(directory.Path, "settings.json"));
        var settings = TwoWorkspaces();
        var id = settings.Workspaces[1].Id;

        await service.SaveAsync(settings);
        var loaded = await service.LoadAsync();

        Assert.Equal(id, loaded.Workspaces[1].Id);
    }

    // ---- RootFolder is no longer stored ------------------------------------------------------------------------

    [Fact]
    public void The_root_folder_follows_the_active_workspace()
    {
        var settings = TwoWorkspaces();
        Assert.Equal(@"C:\Posao", settings.RootFolder);

        WorkspaceCatalog.Activate(settings, "Dom");

        Assert.Equal(@"C:\Dom", settings.RootFolder);
    }

    [Fact]
    public async Task The_root_folder_is_not_written_to_settings_json()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");

        await new SettingsService(path).SaveAsync(TwoWorkspaces());

        var json = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("RootFolder", json);
        Assert.Contains("ActiveWorkspace", json);
    }

    [Fact]
    public async Task A_stored_root_folder_that_disagrees_with_the_active_workspace_is_ignored()
    {
        // What the previous version wrote: the workspaces plus a copy of the active one's folder.
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        await File.WriteAllTextAsync(path,
            "{ \"RootFolder\": \"C:\\\\Staro\", " +
            "\"Workspaces\": [ { \"Name\": \"Posao\", \"Path\": \"C:\\\\Posao\" }, { \"Name\": \"Dom\", \"Path\": \"C:\\\\Dom\" } ], " +
            "\"ActiveWorkspace\": \"Dom\" }");

        var settings = await new SettingsService(path).LoadAsync();
        WorkspaceCatalog.Normalize(settings);

        Assert.Equal(@"C:\Dom", settings.RootFolder);
        Assert.Equal(2, settings.Workspaces.Count);
    }

    [Fact]
    public async Task Settings_without_any_workspace_have_no_root_folder()
    {
        using var directory = new TempDirectory();
        var settings = await new SettingsService(Path.Combine(directory.Path, "none.json")).LoadAsync();
        WorkspaceCatalog.Normalize(settings);

        Assert.Null(settings.RootFolder);
        Assert.Null(settings.ActiveWorkspace);
    }

    // ---- Per-workspace MCP permissions -----------------------------------------------------

    [Fact]
    public void A_new_workspace_has_the_server_and_writing_on_tagging_off()
    {
        var workspace = new Workspace("A", @"C:\A");

        Assert.True(workspace.McpEnabled);
        Assert.True(workspace.McpAllowCreate);
        Assert.True(workspace.McpAllowEdit);
        Assert.False(workspace.McpTagNewDocuments);
    }

    [Fact]
    public void Permissions_stay_when_a_workspace_is_renamed()
    {
        var settings = TwoWorkspaces();
        var work = settings.Workspaces[0];
        work.McpEnabled = true;
        work.McpAllowCreate = true;

        WorkspaceCatalog.Update(settings, work, "Nova imena", @"C:\Posao");

        Assert.True(work.McpEnabled);
        Assert.True(work.McpAllowCreate);
    }

    [Theory]
    [InlineData(@"C:\Posao", true)]
    [InlineData(@"c:\posao\", true)]
    [InlineData(@"C:\Posao\..\Posao", true)]
    [InlineData(@"C:\Privatno", false)]
    [InlineData(@"D:\Posao", false)]
    public void Permissions_are_reset_when_the_workspace_points_to_another_folder(string newPath, bool stays)
    {
        var settings = TwoWorkspaces();
        var work = settings.Workspaces[0];
        work.McpEnabled = true;
        work.McpAllowCreate = true;
        work.McpAllowEdit = true;

        WorkspaceCatalog.Update(settings, work, "Posao", newPath);

        Assert.Equal(stays, work.McpEnabled);
        Assert.Equal(stays, work.McpAllowCreate);
        Assert.Equal(stays, work.McpAllowEdit);
    }

    [Fact]
    public void Moving_one_workspace_does_not_touch_another()
    {
        var settings = TwoWorkspaces();
        settings.Workspaces.ForEach(w => w.McpEnabled = true);

        WorkspaceCatalog.Update(settings, settings.Workspaces[0], "Posao", @"C:\Drugo");

        Assert.False(settings.Workspaces[0].McpEnabled);
        Assert.True(settings.Workspaces[1].McpEnabled);
    }

    [Fact]
    public async Task Workspace_settings_are_saved_and_read_back_inside_the_workspace()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        var service = new SettingsService(path);
        var settings = TwoWorkspaces();
        settings.Workspaces[0].McpEnabled = false;
        settings.Workspaces[1].McpEnabled = true;
        settings.Workspaces[1].McpAllowCreate = false;
        settings.Workspaces[1].McpAllowEdit = true;

        await service.SaveAsync(settings);
        var loaded = await service.LoadAsync();

        Assert.False(loaded.Workspaces[0].McpEnabled);
        Assert.True(loaded.Workspaces[1].McpEnabled);
        Assert.False(loaded.Workspaces[1].McpAllowCreate);
        Assert.True(loaded.Workspaces[1].McpAllowEdit);

        var json = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("McpWorkspaces", json);
    }

    [Fact]
    public async Task A_workspace_stored_without_permissions_loads_with_everything_off()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        await File.WriteAllTextAsync(path,
            "{ \"Workspaces\": [ { \"Name\": \"Posao\", \"Path\": \"C:\\\\Posao\" } ], \"ActiveWorkspace\": \"Posao\" }");

        var settings = await new SettingsService(path).LoadAsync();
        WorkspaceCatalog.Normalize(settings);

        Assert.False(settings.Workspaces[0].McpEnabled);
        Assert.False(settings.Workspaces[0].McpAllowCreate);
        Assert.False(settings.Workspaces[0].McpAllowEdit);
    }
}
