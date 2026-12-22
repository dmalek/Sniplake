using System.Text.Json;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectLocationsTests
{
    private static RootFolderPaths PathsIn(TempDirectory temp)
    {
        var paths = new RootFolderPaths();
        paths.Set(Path.Combine(temp.Path, "ws"));
        return paths;
    }

    [Fact]
    public void A_project_is_inside_the_workspace_unless_it_is_registered()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);

        Assert.Equal(Path.Combine(paths.Projects, "CRM"), paths.Locations.FolderOf("CRM"));
        Assert.Equal(Path.Combine(paths.Projects, "CRM"), paths.Locations.FolderOf("/CRM/"));
        Assert.False(paths.Locations.IsExternal("CRM"));
        Assert.Empty(paths.Locations.ExternalNames);
    }

    [Fact]
    public void A_registered_project_is_found_where_it_was_put_whatever_the_letter_case()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        var elsewhere = Path.Combine(temp.Path, "elsewhere", "Erp");

        paths.Locations.Set([new ExternalProject("ERP", elsewhere)]);

        Assert.Equal(elsewhere, paths.Locations.FolderOf("erp"));
        Assert.True(paths.Locations.IsExternal("Erp"));
        Assert.Equal(["ERP"], paths.Locations.ExternalNames);
        Assert.Equal(Path.Combine(paths.Projects, "CRM"), paths.Locations.FolderOf("CRM"));
    }

    [Fact]
    public void Entries_that_cannot_work_are_ignored_and_the_first_of_a_repeated_name_counts()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        var first = Path.Combine(temp.Path, "a");

        paths.Locations.Set(
        [
            new ExternalProject("A/B", first),
            new ExternalProject(".hidden", first),
            new ExternalProject("", first),
            new ExternalProject("Relative", @"some\folder"),
            new ExternalProject("Good", first),
            new ExternalProject("good", Path.Combine(temp.Path, "b")),
        ]);

        Assert.Equal(["Good"], paths.Locations.ExternalNames);
        Assert.Equal(first, paths.Locations.FolderOf("good"));
    }

    [Fact]
    public void Setting_null_removes_all_registered_projects()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        paths.Locations.Set([new ExternalProject("ERP", Path.Combine(temp.Path, "erp"))]);

        paths.Locations.Set(null);

        Assert.False(paths.Locations.IsExternal("ERP"));
    }

    [Fact]
    public async Task The_properties_of_an_external_project_are_kept_in_its_own_folder()
    {
        using var temp = new TempDirectory();
        var paths = PathsIn(temp);
        var elsewhere = Path.Combine(temp.Path, "elsewhere", "Erp");
        Directory.CreateDirectory(elsewhere);
        paths.Locations.Set([new ExternalProject("ERP", elsewhere)]);
        var service = new ProjectInfoService(paths);

        await service.SetAsync("ERP", new ProjectInfo("ERP", "Opis"));

        Assert.True(File.Exists(Path.Combine(elsewhere, ProjectInfoFile.FileName)));
        Assert.Equal("Opis", (await service.GetAsync("ERP")).Description);
        Assert.False(Directory.Exists(Path.Combine(paths.Projects, "ERP")));
    }

    [Fact]
    public async Task The_list_in_the_workspace_file_says_where_projects_are_and_which_are_off()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(Path.Combine(temp.Path, "ws"));
        Directory.CreateDirectory(paths.Root);
        var erp = Path.Combine(temp.Path, "Erp");
        Directory.CreateDirectory(erp);

        await WorkspaceMarker.WriteAsync(paths.Root, "id1", "W", replace: false);
        await WorkspaceMarker.WriteProjectsAsync(paths.Root, [
            new WorkspaceProjectEntry("ERP", "../Erp"), new WorkspaceProjectEntry("CRM", Enabled: false), new WorkspaceProjectEntry("A/B", "x")]);
        paths.Locations.Apply(await WorkspaceMarker.ReadProjectsAsync(paths.Root));

        Assert.Equal(Path.GetFullPath(erp), paths.Locations.FolderOf("ERP"));
        Assert.True(paths.Locations.IsDisabled("crm"));
        Assert.False(paths.Locations.IsDisabled("ERP"));
        Assert.Equal(["ERP"], paths.Locations.ExternalNames);
        Assert.Equal("id1", (await WorkspaceMarker.ReadAsync(paths.Root))!.Id); // the rest of the file is kept
    }

    [Fact]
    public async Task The_registry_adds_switches_off_and_removes_without_touching_folders()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(Path.Combine(temp.Path, "ws"));
        Directory.CreateDirectory(Path.Combine(paths.Projects, "CRM"));
        var erp = Path.Combine(temp.Path, "Erp");
        Directory.CreateDirectory(erp);
        File.WriteAllText(Path.Combine(erp, "a.md"), "---\n_title: A\n---\n");

        await ProjectRegistry.AddAsync(paths, "ERP", erp);
        await ProjectRegistry.SetEnabledAsync(paths, "CRM", enabled: false);

        var entries = await WorkspaceMarker.ReadProjectsAsync(paths.Root);
        Assert.Equal("../Erp", entries.Single(e => e.Name == "ERP").Path);
        Assert.False(entries.Single(e => e.Name == "CRM").Enabled);
        Assert.False(new ProjectCatalog(paths).Find("CRM")!.Enabled);

        await ProjectRegistry.SetEnabledAsync(paths, "CRM", enabled: true);
        await ProjectRegistry.RemoveAsync(paths, "ERP");

        Assert.Empty(await WorkspaceMarker.ReadProjectsAsync(paths.Root));
        Assert.True(File.Exists(Path.Combine(erp, "a.md")));
        Assert.True(Directory.Exists(Path.Combine(paths.Projects, "CRM")));
    }

    [Fact]
    public async Task A_project_that_is_off_loads_no_documents_and_lists_only_its_name()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(Path.Combine(temp.Path, "ws"));
        var folder = Path.Combine(paths.Projects, "CRM", "Plans");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.md"), "---\n_title: A\n---\n");
        var resolver = FolderPathResolver.ForProjects(paths);
        var repository = new DocumentRepository(resolver, new DocumentSerializer());
        var folders = new DocumentFolderService(resolver, new FolderTemplateAssignments(paths));
        Assert.Single((await repository.LoadAllAsync()).Documents);

        await ProjectRegistry.SetEnabledAsync(paths, "CRM", enabled: false);

        Assert.Empty((await repository.LoadAllAsync()).Documents);
        Assert.Equal(["CRM"], await folders.ListAsync());
    }

    [Fact]
    public async Task The_registry_refuses_a_folder_inside_the_workspace_and_a_taken_name()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(Path.Combine(temp.Path, "ws"));
        Directory.CreateDirectory(Path.Combine(paths.Projects, "CRM"));
        var erp = Path.Combine(temp.Path, "Erp");
        Directory.CreateDirectory(erp);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectRegistry.AddAsync(paths, "X", Path.Combine(paths.Projects, "CRM")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectRegistry.AddAsync(paths, "crm", erp));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectRegistry.AddAsync(paths, "a/b", erp));
        Assert.Empty(await WorkspaceMarker.ReadProjectsAsync(paths.Root));
    }
}
