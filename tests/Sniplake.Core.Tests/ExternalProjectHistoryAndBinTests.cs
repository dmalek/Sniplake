using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>The versions and the recycle bin of a project outside the workspace live in its own folder, like those of any project.</summary>
public class ExternalProjectHistoryAndBinTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RootFolderPaths _paths = new();
    private readonly string _erp;
    private readonly DocumentSerializer _serializer = new();
    private readonly ProjectHistory _history;
    private readonly ProjectRecycleBin _bin;
    private readonly DocumentRepository _repository;

    public ExternalProjectHistoryAndBinTests()
    {
        _paths.Set(Path.Combine(_temp.Path, "ws"));
        Directory.CreateDirectory(Path.Combine(_paths.Projects, "CRM"));
        _erp = Path.Combine(_temp.Path, "elsewhere", "Erp");
        Directory.CreateDirectory(_erp);
        _paths.Locations.Set([new ExternalProject("ERP", _erp)]);

        _history = new ProjectHistory(() => _paths.Projects, rootIsProject: false, _serializer, HistoryAuthorKind.User, locations: _paths.Locations);
        _bin = new ProjectRecycleBin(() => _paths.Projects, _serializer, locations: _paths.Locations);
        _repository = new DocumentRepository(FolderPathResolver.ForProjects(_paths), _serializer, history: _history);
    }

    public void Dispose() => _temp.Dispose();

    private async Task<Document> SaveAsync(string folder, string title, string content = "text")
    {
        var document = new Document { FolderPath = folder, Title = title, Content = content };
        await _repository.SaveAsync(document);
        return document;
    }

    [Fact]
    public async Task A_saved_document_keeps_its_versions_in_the_history_folder_of_the_project()
    {
        var document = await SaveAsync("ERP/Plans", "Plan", "one");

        var versions = await _history.ListAsync(_erp, DocumentId.Get(document)!);

        var version = Assert.Single(versions);
        Assert.Equal(Path.Combine(_erp, ".history"), Path.GetDirectoryName(version.FilePath));
        Assert.False(Directory.Exists(Path.Combine(_paths.Projects, "ERP")));
    }

    [Fact]
    public async Task Moving_a_document_into_a_project_outside_takes_its_versions_along()
    {
        var document = await SaveAsync("CRM/Plans", "Plan", "one");
        var id = DocumentId.Get(document)!;
        var oldPath = document.RelativePath!;

        await _repository.MoveAsync(document, "ERP/Plans");
        await _history.TransferAfterMoveAsync(oldPath, document.RelativePath!);

        Assert.Empty(await _history.ListAsync(Path.Combine(_paths.Projects, "CRM"), id));
        Assert.NotEmpty(await _history.ListAsync(_erp, id));
    }

    [Fact]
    public async Task Deleting_a_document_puts_it_in_the_bin_of_the_project_and_restoring_brings_it_back()
    {
        var document = await SaveAsync("ERP/Plans", "Plan");

        Assert.True(await _bin.IsEnabledAsync(document.RelativePath!));
        var item = await _bin.TrashAsync(document.RelativePath!);

        Assert.False(File.Exists(Path.Combine(_erp, "Plans", "plan.md")));
        Assert.Equal(Path.Combine(_erp, ".recycle-bin"), Path.GetDirectoryName(item.FilePath));
        var listed = Assert.Single(await _bin.ListAsync("ERP"));
        Assert.Equal("ERP/Plans/plan.md", listed.Location);

        var restored = await _bin.RestoreAsync(listed);

        Assert.Equal("ERP/Plans/plan.md", restored);
        Assert.True(File.Exists(Path.Combine(_erp, "Plans", "plan.md")));
        Assert.Empty(await _bin.ListAsync("ERP"));
    }

    [Fact]
    public async Task Deleting_a_folder_bins_every_document_in_it_with_the_path_of_the_workspace()
    {
        await SaveAsync("ERP/Plans", "A");
        await SaveAsync("ERP/Plans/Q1", "B");
        await SaveAsync("ERP/Other", "C");

        var items = await _bin.TrashFolderAsync("ERP/Plans");

        Assert.Equal(["ERP/Plans/Q1/b.md", "ERP/Plans/a.md"], items.Select(i => i.Location).Order(StringComparer.Ordinal));
        Assert.True(File.Exists(Path.Combine(_erp, "Other", "c.md")));
    }

    [Fact]
    public void The_bin_counts_a_project_outside_the_workspace_as_a_project()
    {
        Assert.Equal(["CRM", "ERP"], _bin.Projects().Order());
    }
}
