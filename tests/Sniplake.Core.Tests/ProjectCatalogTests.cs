using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectCatalogTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RootFolderPaths _paths = new();

    public ProjectCatalogTests()
    {
        _paths.Set(Path.Combine(_temp.Path, "ws"));
        Directory.CreateDirectory(Path.Combine(_paths.Projects, "CRM"));
        Directory.CreateDirectory(Path.Combine(_paths.Projects, ".hidden"));
        File.WriteAllText(Path.Combine(_paths.Projects, "loose.md"), "x");
    }

    public void Dispose() => _temp.Dispose();

    private string Outside(string name)
    {
        var folder = Path.Combine(_temp.Path, "elsewhere", name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public void Projects_of_the_workspace_are_the_visible_folders_of_the_first_level()
    {
        var project = Assert.Single(new ProjectCatalog(_paths).List());

        Assert.Equal("CRM", project.Name);
        Assert.True(project.InWorkspace);
        Assert.Equal(Path.Combine(_paths.Projects, "CRM"), project.Folder);
    }

    [Fact]
    public void Projects_from_elsewhere_are_listed_with_the_others_sorted_by_name()
    {
        var erp = Outside("Erp");
        _paths.Locations.Set([new ExternalProject("ERP", erp), new ExternalProject("Alfa", Outside("a"))]);

        var projects = new ProjectCatalog(_paths).List();

        Assert.Equal(["Alfa", "CRM", "ERP"], projects.Select(p => p.Name));
        Assert.Equal([false, true, false], projects.Select(p => p.InWorkspace));
        Assert.Equal(erp, projects[2].Folder);
    }

    [Fact]
    public void A_project_from_elsewhere_wins_over_a_folder_of_the_same_name_in_the_workspace()
    {
        var crm = Outside("crm");
        _paths.Locations.Set([new ExternalProject("crm", crm)]);

        var project = Assert.Single(new ProjectCatalog(_paths).List());

        Assert.False(project.InWorkspace);
        Assert.Equal(crm, project.Folder);
    }

    [Fact]
    public void Find_ignores_letter_case_and_knows_when_a_folder_is_gone()
    {
        var erp = Outside("Erp");
        _paths.Locations.Set([new ExternalProject("ERP", erp)]);
        var catalog = new ProjectCatalog(_paths);

        Assert.Equal("CRM", catalog.Find(" crm ")?.Name);
        Assert.True(catalog.Find("erp")!.Exists);
        Assert.Null(catalog.Find("nope"));
        Assert.Null(catalog.Find(""));

        Directory.Delete(erp);
        Assert.False(catalog.Find("erp")!.Exists);
    }
}
