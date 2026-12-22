using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>Renaming a project from elsewhere changes only the name it is used under; its folders keep their names.</summary>
public class ExternalProjectRenameTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RootFolderPaths _paths = new();
    private readonly string _erp;
    private readonly DocumentSerializer _serializer = new();

    public ExternalProjectRenameTests()
    {
        _paths.Set(Path.Combine(_temp.Path, "ws"));
        Directory.CreateDirectory(Path.Combine(_paths.Projects, "CRM"));
        _erp = Path.Combine(_temp.Path, "elsewhere", "Erp");
        Directory.CreateDirectory(_erp);
    }

    public void Dispose() => _temp.Dispose();

    private async Task AddErpAsync()
    {
        await ProjectRegistry.AddAsync(_paths, "ERP", _erp);
    }

    [Fact]
    public async Task Renaming_changes_the_name_and_keeps_the_folder_and_the_data_folder()
    {
        await AddErpAsync();
        var data = _paths.Locations.External.Single().DataFolder;

        await ProjectRegistry.RenameAsync(_paths, "ERP", "Finance");

        var project = Assert.Single(_paths.Locations.External);
        Assert.Equal("Finance", project.Name);
        Assert.Equal(_erp, project.Path);
        Assert.Equal(data, project.DataFolder);
        var saved = Assert.Single(await WorkspaceMarker.ReadProjectsAsync(_paths.Root));
        Assert.Equal(("Finance", data), (saved.Name, saved.DataFolder));
        Assert.Equal(["CRM", "Finance"], new ProjectCatalog(_paths).List().Select(p => p.Name));
    }

    [Fact]
    public async Task A_name_that_is_taken_or_not_a_folder_name_is_refused_and_a_change_of_letter_case_is_allowed()
    {
        await AddErpAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectRegistry.RenameAsync(_paths, "ERP", "crm"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectRegistry.RenameAsync(_paths, "ERP", "a/b"));
        await ProjectRegistry.RenameAsync(_paths, "ERP", "erp");

        Assert.Equal("erp", Assert.Single(_paths.Locations.External).Name);
    }

    [Fact]
    public async Task A_project_in_the_workspace_cannot_be_renamed_this_way()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProjectRegistry.RenameAsync(_paths, "CRM", "Sales"));
    }

    [Fact]
    public async Task The_items_in_the_bin_follow_the_new_name_and_can_be_restored_under_it()
    {
        await AddErpAsync();
        var bin = new ProjectRecycleBin(() => _paths.Projects, _serializer, locations: _paths.Locations);
        var repository = new DocumentRepository(
            FolderPathResolver.ForProjects(_paths), _serializer,
            history: new ProjectHistory(() => _paths.Projects, rootIsProject: false, _serializer, HistoryAuthorKind.User, locations: _paths.Locations));
        var document = new Document { FolderPath = "ERP/Plans", Title = "Plan", Content = "one" };
        await repository.SaveAsync(document);
        await bin.TrashAsync(document.RelativePath!);

        await ProjectRegistry.RenameAsync(_paths, "ERP", "Finance");
        await bin.RenameProjectAsync("ERP", "Finance");

        var item = Assert.Single(await bin.ListAsync("Finance"));
        Assert.Equal("Finance/Plans/plan.md", item.Location);
        Assert.Equal("Finance/Plans/plan.md", await bin.RestoreAsync(item));
        Assert.True(File.Exists(Path.Combine(_erp, "Plans", "plan.md")));
    }

    [Fact]
    public async Task The_default_templates_of_its_folders_follow_the_new_name()
    {
        await AddErpAsync();
        var assignments = new FolderTemplateAssignments(_paths);
        await assignments.SetAsync("ERP/Plans", "plan.md");

        await assignments.MoveAsync("ERP", "Finance");

        Assert.Equal("plan.md", await assignments.GetOwnAsync("Finance/Plans"));
        Assert.Null(await assignments.GetOwnAsync("ERP/Plans"));
    }
}
