using Sniplake.Core.Search;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>A project whose folder is outside the workspace behaves like one inside it: the same paths, index and folder rules.</summary>
public class ExternalProjectTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RootFolderPaths _paths = new();
    private readonly string _erp;
    private readonly DocumentRepository _repository;
    private readonly DocumentFolderService _folders;
    private readonly DocumentService _service;
    private readonly DocumentIndex _index;

    public ExternalProjectTests()
    {
        _paths.Set(Path.Combine(_temp.Path, "ws"));
        new RootFolderService().EnsureStructureAsync(_paths.Root).GetAwaiter().GetResult();
        _erp = Path.Combine(_temp.Path, "elsewhere", "Erp");
        Directory.CreateDirectory(_erp);
        _paths.Locations.Set([new ExternalProject("ERP", _erp)]);

        var serializer = new DocumentSerializer();
        var assignments = new FolderTemplateAssignments(_paths);
        var resolver = FolderPathResolver.ForProjects(_paths);
        _repository = new DocumentRepository(resolver, serializer);
        _folders = new DocumentFolderService(resolver, assignments);
        _index = new DocumentIndex(_repository);
        _service = new DocumentService(new TemplateService(_paths, serializer, assignments), _repository, _folders, _index);
    }

    public void Dispose() => _temp.Dispose();

    private string Inside(params string[] parts) => Path.Combine([_paths.Projects, .. parts]);

    [Fact]
    public async Task A_document_is_written_to_the_folder_of_the_project_but_keeps_the_workspace_path()
    {
        var document = await _service.CreateAsync("ERP/Plans", "Prvi plan");

        Assert.Equal("ERP/Plans/prvi-plan.md", document.RelativePath);
        Assert.True(File.Exists(Path.Combine(_erp, "Plans", "prvi-plan.md")));
        Assert.False(Directory.Exists(Inside("ERP")));
        Assert.Equal("Prvi plan", (await _repository.LoadAsync("ERP/Plans/prvi-plan.md"))!.Title);
    }

    [Fact]
    public async Task Loading_everything_finds_both_kinds_of_projects()
    {
        await _service.CreateAsync("ERP/Plans", "Vanjski");
        await _service.CreateAsync("CRM/Plans", "Unutarnji");
        Directory.CreateDirectory(Path.Combine(_erp, ".history"));
        File.WriteAllText(Path.Combine(_erp, ".history", "old.md"), "---\n_title: Stari\n---\n");

        var result = await _repository.LoadAllAsync();

        Assert.Equal(["CRM/Plans/unutarnji.md", "ERP/Plans/vanjski.md"], result.Documents.Select(d => d.RelativePath!).Order());
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task A_folder_of_the_workspace_with_the_name_of_an_external_project_is_ignored()
    {
        Directory.CreateDirectory(Inside("ERP", "Old"));
        File.WriteAllText(Inside("ERP", "Old", "shadow.md"), "---\n_title: Sjena\n---\n");
        await _service.CreateAsync("ERP/Plans", "Pravi");

        var result = await _repository.LoadAllAsync();

        Assert.Equal(["Pravi"], result.Documents.Select(d => d.Title));
        Assert.DoesNotContain("ERP/Old", await _folders.ListAsync());
    }

    [Fact]
    public async Task A_project_whose_folder_is_missing_is_skipped()
    {
        await _service.CreateAsync("CRM/Plans", "Unutarnji");
        Directory.Delete(_erp, recursive: true);

        var result = await _repository.LoadAllAsync();

        Assert.Equal(["Unutarnji"], result.Documents.Select(d => d.Title));
        Assert.Contains("ERP", await _folders.ListAsync()); // still listed, so it can be taken out of the workspace
    }

    [Fact]
    public async Task The_folders_of_the_project_are_listed_under_its_name()
    {
        await _folders.CreateAsync("ERP/Plans/Q1");
        await _folders.CreateAsync("CRM/Plans");

        var folders = await _folders.ListAsync();

        Assert.Equal(["CRM", "CRM/Plans", "ERP", "ERP/Plans", "ERP/Plans/Q1"], folders);
    }

    [Fact]
    public async Task A_path_cannot_leave_the_folder_of_the_project()
    {
        var resolver = FolderPathResolver.ForProjects(_paths);

        Assert.Throws<ArgumentException>(() => resolver.ResolveFolder("ERP/../CRM"));
        Assert.Throws<ArgumentException>(() => resolver.ResolveFile("ERP/../../x.md"));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _folders.CreateAsync("ERP/../Other"));
    }

    [Fact]
    public async Task The_folder_of_the_project_itself_cannot_be_renamed_moved_or_deleted()
    {
        await _folders.CreateAsync("CRM/Plans");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _folders.RenameAsync("ERP", "Other"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _folders.MoveAsync("ERP", "CRM/Plans"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _folders.DeleteAsync("ERP", deleteContents: true));
        Assert.True(Directory.Exists(_erp));
    }

    [Fact]
    public async Task Folders_and_documents_move_between_a_project_inside_and_one_outside()
    {
        await _service.CreateAsync("CRM/Plans", "Plan");
        await _folders.CreateAsync("ERP/Archive");

        await _folders.MoveAsync("CRM/Plans", "ERP/Archive");

        Assert.True(File.Exists(Path.Combine(_erp, "Archive", "Plans", "plan.md")));
        Assert.False(Directory.Exists(Inside("CRM", "Plans")));

        var moved = await _service.MoveAsync("ERP/Archive/Plans/plan.md", "CRM");
        Assert.Equal("CRM/plan.md", moved.RelativePath);
        Assert.True(File.Exists(Inside("CRM", "plan.md")));
        Assert.False(File.Exists(Path.Combine(_erp, "Archive", "Plans", "plan.md")));
    }

    [Fact]
    public async Task The_index_follows_documents_of_the_project()
    {
        await _index.ReloadAsync();
        var document = await _service.CreateAsync("ERP/Plans", "Plan");

        Assert.Equal("ERP/Plans/plan.md", Assert.Single(_index.Documents).Document.IndexKey);

        await _service.DeleteAsync(document.RelativePath!);
        Assert.Empty(_index.Documents);
        Assert.False(File.Exists(Path.Combine(_erp, "Plans", "plan.md")));
    }

    [Fact]
    public async Task The_watcher_sees_changes_made_by_hand_in_the_folder_of_the_project()
    {
        await _index.ReloadAsync();
        using var watcher = new DocumentsWatcher(_paths, _index, TimeSpan.FromMilliseconds(50));
        watcher.Start();

        Directory.CreateDirectory(Path.Combine(_erp, "Plans"));
        await File.WriteAllTextAsync(Path.Combine(_erp, "Plans", "rucno.md"), "---\n_title: Rucno\n---\n");

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && !_index.Documents.Any(d => d.Document.RelativePath == "ERP/Plans/rucno.md"))
        {
            await Task.Delay(50);
        }

        Assert.Contains(_index.Documents, d => d.Document.RelativePath == "ERP/Plans/rucno.md");
    }

    [Fact]
    public void The_watcher_starts_even_when_only_a_project_outside_exists()
    {
        Directory.Delete(_paths.Projects, recursive: true);
        using var watcher = new DocumentsWatcher(_paths, _index);

        watcher.Start(); // must not throw
    }
}
