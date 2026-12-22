using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>
/// A project outside the workspace keeps its <c>.sniplake-project.json</c>, history and recycle bin in its data folder in
/// <c>projects/.external/</c>, so its own folder (maybe a git repository) holds nothing but the documents.
/// </summary>
public class ExternalProjectDataFolderTests : IDisposable
{
    private const string Data = "ERP_1a2b3c4d";

    private readonly TempDirectory _temp = new();
    private readonly RootFolderPaths _paths = new();
    private readonly string _erp;
    private readonly string _dataFolder;
    private readonly DocumentSerializer _serializer = new();
    private readonly ProjectHistory _history;
    private readonly ProjectRecycleBin _bin;
    private readonly DocumentRepository _repository;

    public ExternalProjectDataFolderTests()
    {
        _paths.Set(Path.Combine(_temp.Path, "ws"));
        _erp = Path.Combine(_temp.Path, "elsewhere", "Erp");
        Directory.CreateDirectory(_erp);
        _dataFolder = Path.Combine(_paths.Projects, ".external", Data);
        _paths.Locations.Set([new ExternalProject("ERP", _erp, Data)]);

        _history = new ProjectHistory(() => _paths.Projects, rootIsProject: false, _serializer, HistoryAuthorKind.User, locations: _paths.Locations);
        _bin = new ProjectRecycleBin(() => _paths.Projects, _serializer, locations: _paths.Locations);
        _repository = new DocumentRepository(FolderPathResolver.ForProjects(_paths), _serializer, history: _history);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_data_folder_of_a_project_with_one_is_in_the_hidden_external_folder_and_of_any_other_its_own_folder()
    {
        Assert.Equal(_dataFolder, _paths.Locations.DataFolderOf("ERP"));
        Assert.Equal(Path.Combine(_paths.Projects, "CRM"), _paths.Locations.DataFolderOf("CRM"));
    }

    [Fact]
    public void A_project_from_elsewhere_without_a_data_folder_keeps_its_data_in_its_own_folder()
    {
        _paths.Locations.Set([new ExternalProject("ERP", _erp)]);

        Assert.Equal(_erp, _paths.Locations.DataFolderOf("ERP"));
    }

    [Fact]
    public void The_data_folders_are_no_projects()
    {
        Directory.CreateDirectory(_dataFolder);

        Assert.Equal(["ERP"], new ProjectCatalog(_paths).List().Select(p => p.Name));
    }

    [Fact]
    public async Task Versions_and_bin_items_go_to_the_data_folder_and_the_project_folder_stays_clean()
    {
        var document = new Document { FolderPath = "ERP/Plans", Title = "Plan", Content = "one" };
        await _repository.SaveAsync(document);

        var version = Assert.Single(await _history.ListAsync(_dataFolder, DocumentId.Get(document)!));
        Assert.Equal(Path.Combine(_dataFolder, ".history"), Path.GetDirectoryName(version.FilePath));

        var item = await _bin.TrashAsync(document.RelativePath!);
        Assert.Equal(Path.Combine(_dataFolder, ".recycle-bin"), Path.GetDirectoryName(item.FilePath));
        Assert.Equal("ERP/Plans/plan.md", Assert.Single(await _bin.ListAsync("ERP")).Location);

        Assert.False(Directory.Exists(Path.Combine(_erp, ".history")));
        Assert.False(Directory.Exists(Path.Combine(_erp, ".recycle-bin")));
        Assert.False(File.Exists(Path.Combine(_erp, ProjectInfoFile.FileName)));
    }

    [Fact]
    public async Task The_properties_of_the_project_are_read_and_written_in_the_data_folder()
    {
        var service = new ProjectInfoService(_paths);

        await service.SetAsync("ERP", new ProjectInfo("ERP") { Description = "d" });

        Assert.True(File.Exists(Path.Combine(_dataFolder, ProjectInfoFile.FileName)));
        Assert.False(File.Exists(Path.Combine(_erp, ProjectInfoFile.FileName)));
        Assert.Equal("d", (await service.GetAsync("ERP")).Description);
    }

    [Fact]
    public async Task Adding_a_project_gives_it_a_data_folder_named_after_it_with_a_unique_part()
    {
        Directory.CreateDirectory(_paths.Projects);
        var other = Path.Combine(_temp.Path, "elsewhere", "Other");
        Directory.CreateDirectory(other);

        await ProjectRegistry.AddAsync(_paths, "Other", other);

        var data = Assert.Single(_paths.Locations.External, p => p.Name == "Other").DataFolder;
        Assert.Matches("^Other_[0-9a-f]{8}$", data);
        Assert.Equal(data, (await WorkspaceMarker.ReadProjectsAsync(_paths.Root)).Single(e => e.Name == "Other").DataFolder);
    }
}
