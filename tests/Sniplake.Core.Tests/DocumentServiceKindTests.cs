using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>A project document carries its kind in <c>_kind</c>, written when it is created; the folder it lies in never gives a kind.</summary>
public class DocumentServiceKindTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            new RootFolderService().EnsureStructureAsync(_temp.Path).GetAwaiter().GetResult();
            Info = new ProjectInfoService(Paths);

            var serializer = new DocumentSerializer();
            var assignments = new FolderTemplateAssignments(Paths);
            var templates = new TemplateService(Paths, serializer, assignments);
            var resolver = FolderPathResolver.ForProjects(Paths);
            Repository = new DocumentRepository(resolver, serializer);
            var folders = new DocumentFolderService(resolver, assignments);
            Index = new DocumentIndex(Repository);
            Documents = new DocumentService(templates, Repository, folders, Index, projectInfo: Info);
            Kinds = new ProjectKindService(Paths, Info);
            Folders = folders;
        }

        public RootFolderPaths Paths { get; }
        public ProjectInfoService Info { get; }
        public DocumentRepository Repository { get; }
        public DocumentIndex Index { get; }
        public DocumentService Documents { get; }
        public ProjectKindService Kinds { get; }
        public DocumentFolderService Folders { get; }

        public async Task CreateProjectAsync()
        {
            Directory.CreateDirectory(Path.Combine(Paths.Projects, "P"));
            await Info.SetAsync("P", new ProjectInfo("P"));
            await Kinds.EnableAsync("P", DocumentKind.Plan);
            await Kinds.EnableAsync("P", DocumentKind.Analysis);
        }

        public void Dispose() => _temp.Dispose();
    }

    private static async Task<Document> ReloadAsync(Fixture f, Document document) => (await f.Repository.LoadAsync(document.RelativePath!))!;

    [Fact]
    public async Task A_document_created_in_a_folder_named_like_a_kind_has_no_kind()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync();
        Directory.CreateDirectory(Path.Combine(f.Paths.Projects, "P", "plans"));

        var document = await f.Documents.CreateAsync("P/plans", "Roadmap");

        Assert.Null(DocumentKindField.Get(await ReloadAsync(f, document)));
    }

    [Fact]
    public async Task A_document_created_with_a_kind_has_it_wherever_it_lies()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync();

        var document = await f.Documents.CreateAsync("P/Misc", "Findings", kind: DocumentKind.Analysis);

        Assert.Equal(DocumentKind.Analysis, DocumentKindField.Get(await ReloadAsync(f, document)));
    }

    [Fact]
    public async Task A_document_without_a_kind_has_none()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync();

        var document = await f.Documents.CreateAsync("P/Misc", "Loose");

        Assert.Null(DocumentKindField.Get(await ReloadAsync(f, document)));
    }

    [Fact]
    public async Task Moving_a_document_keeps_its_kind()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync();

        var document = await f.Documents.CreateAsync("P/Misc", "Findings", kind: DocumentKind.Plan);
        var moved = await f.Documents.MoveAsync(document.RelativePath!, "P/plans");

        Assert.Equal(DocumentKind.Plan, DocumentKindField.Get(await ReloadAsync(f, moved)));
    }
}
