using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class WorkspaceCatalogTests
{
    private static AppSettings TwoWorkspaces() => new()
    {
        Workspaces = [new Workspace("Work", @"C:\Work"), new Workspace("Home", @"C:\Home")],
        ActiveWorkspace = "Work",
    };

    [Fact]
    public void Normalize_NothingConfigured_StaysEmpty()
    {
        var settings = new AppSettings();

        WorkspaceCatalog.Normalize(settings);

        Assert.Empty(settings.Workspaces);
        Assert.Null(settings.RootFolder);
    }

    [Fact]
    public void Normalize_UnknownActive_FallsBackToFirst()
    {
        var settings = TwoWorkspaces();
        settings.ActiveWorkspace = "Gone";

        WorkspaceCatalog.Normalize(settings);

        Assert.Equal("Work", settings.ActiveWorkspace);
        Assert.Equal(@"C:\Work", settings.RootFolder);
    }

    [Fact]
    public void Activate_SetsRootFolder_CaseInsensitive()
    {
        var settings = TwoWorkspaces();

        Assert.True(WorkspaceCatalog.Activate(settings, "home"));

        Assert.Equal("Home", settings.ActiveWorkspace);
        Assert.Equal(@"C:\Home", settings.RootFolder);
        Assert.False(WorkspaceCatalog.Activate(settings, "Nope"));
    }

    [Theory]
    [InlineData("", @"C:\X", WorkspaceError.NameEmpty)]
    [InlineData("X", "", WorkspaceError.PathEmpty)]
    [InlineData("X", @"relative\dir", WorkspaceError.PathNotAbsolute)]
    [InlineData("work", @"C:\X", WorkspaceError.NameTaken)]
    [InlineData("X", @"c:\home\", WorkspaceError.PathTaken)]
    [InlineData("X", @"C:\X", WorkspaceError.None)]
    public void Validate_ReportsProblems(string name, string path, WorkspaceError expected)
    {
        Assert.Equal(expected, WorkspaceCatalog.Validate(TwoWorkspaces(), name, path));
    }

    [Fact]
    public void Validate_EditingItself_IsNotADuplicate()
    {
        var settings = TwoWorkspaces();

        Assert.Equal(WorkspaceError.None,
            WorkspaceCatalog.Validate(settings, "Work", @"C:\Work", settings.Workspaces[0]));
    }

    [Fact]
    public void Remove_RefusesActiveAndLast()
    {
        var settings = TwoWorkspaces();

        Assert.False(WorkspaceCatalog.Remove(settings, settings.Workspaces[0])); // active
        Assert.True(WorkspaceCatalog.Remove(settings, settings.Workspaces[1]));
        Assert.False(WorkspaceCatalog.Remove(settings, settings.Workspaces[0])); // last
    }

    [Fact]
    public void Update_ActiveWorkspace_KeepsRootFolderInSync()
    {
        var settings = TwoWorkspaces();

        WorkspaceCatalog.Update(settings, settings.Workspaces[0], "Job", @"D:\Job");

        Assert.Equal("Job", settings.ActiveWorkspace);
        Assert.Equal(@"D:\Job", settings.RootFolder);
    }

    [Fact]
    public async Task Workspaces_SurviveSaveAndLoad()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(Path.Combine(temp.Path, "settings.json"));

        await service.SaveAsync(TwoWorkspaces());
        var loaded = await service.LoadAsync();

        Assert.Equal(2, loaded.Workspaces.Count);
        Assert.Equal("Work", loaded.ActiveWorkspace);
        Assert.Equal(@"C:\Home", loaded.Workspaces[1].Path);
    }
}
