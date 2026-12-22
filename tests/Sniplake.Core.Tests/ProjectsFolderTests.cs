using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>The <c>projects/</c> folder: documents are written there and the index follows creating, renaming, deleting and changes made by hand.</summary>
public class ProjectsFolderTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            new RootFolderService().EnsureStructureAsync(_temp.Path).GetAwaiter().GetResult();

            var serializer = new DocumentSerializer();
            var assignments = new FolderTemplateAssignments(Paths);
            var templates = new TemplateService(Paths, serializer, assignments);

            var resolver = FolderPathResolver.ForProjects(Paths);
            var repository = new DocumentRepository(resolver, serializer);

            Index = new DocumentIndex(repository);
            Projects = new DocumentService(templates, repository, new DocumentFolderService(resolver, assignments), Index);
        }

        public RootFolderPaths Paths { get; }
        public DocumentIndex Index { get; }
        public DocumentService Projects { get; }

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task EnsureStructure_CreatesProjectsFolder()
    {
        using var f = new Fixture();

        Assert.True(Directory.Exists(f.Paths.Projects));
    }

    [Fact]
    public async Task Create_WritesToProjectsFolder()
    {
        using var f = new Fixture();

        var document = await f.Projects.CreateAsync("CRM/Analyses", "Prva analiza");

        Assert.Equal("CRM/Analyses/prva-analiza.md", document.RelativePath);
        Assert.True(File.Exists(Path.Combine(f.Paths.Projects, "CRM", "Analyses", "prva-analiza.md")));
        Assert.Equal("CRM/Analyses/prva-analiza.md", document.IndexKey);
    }

    [Fact]
    public async Task RenameAndDelete_KeepProjectIndexInSync()
    {
        using var f = new Fixture();
        var document = await f.Projects.CreateAsync("P", "Stari");

        var renamed = await f.Projects.RenameAsync(document.RelativePath!, "Novi");
        Assert.Equal("P/novi.md", renamed.RelativePath);
        Assert.Equal("P/novi.md", Assert.Single(f.Index.Documents).Document.IndexKey);

        await f.Projects.DeleteAsync(renamed.RelativePath!);
        Assert.Empty(f.Index.Documents);
    }

    [Fact]
    public async Task RefreshProject_AddsAndRemovesDocumentsChangedOutsideTheApp()
    {
        using var f = new Fixture();
        var folder = Path.Combine(f.Paths.Projects, "P");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "rucno.md");
        File.WriteAllText(file, "---\n_title: Rucno\n---\n\ntekst\n");

        await f.Index.RefreshAsync("P/rucno.md");
        Assert.Equal("Rucno", Assert.Single(f.Index.Documents).Document.Title);

        File.Delete(file);
        await f.Index.RefreshAsync("P/rucno.md");
        Assert.Empty(f.Index.Documents);
    }
}
