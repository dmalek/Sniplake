using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectDocumentStatusTests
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
            ProjectRepository = new DocumentRepository(resolver, serializer);

            Index = new DocumentIndex(ProjectRepository);
            Projects = new DocumentService(templates, ProjectRepository, new DocumentFolderService(resolver, assignments), Index);
        }

        public RootFolderPaths Paths { get; }
        public DocumentIndex Index { get; }
        public DocumentService Projects { get; }
        public IDocumentRepository ProjectRepository { get; }

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task The_status_of_a_project_document_is_saved_and_the_hand_off_is_kept()
    {
        using var f = new Fixture();
        var doc = await f.Projects.CreateAsync("CRM/Plans", "Plan", initialContent: "x");

        await f.Projects.HandOffAsync(doc.RelativePath!, new HandOff("Review", "repo/docs", true));
        await f.Projects.SetStatusAsync(doc.RelativePath!, DocumentStatus.Out); // set again: the hand-off stays
        var again = (await f.ProjectRepository.LoadAsync(doc.RelativePath!))!;
        Assert.Equal(new HandOff("Review", "repo/docs", true), DocumentStatusField.GetHandOff(again));
        Assert.Contains(f.Index.Documents, n => n.Document.Title == "Plan" && DocumentStatusField.Get(n.Document) == DocumentStatus.Out);

        await f.Projects.SetStatusAsync(doc.RelativePath!, DocumentStatus.Draft);
        var draft = (await f.ProjectRepository.LoadAsync(doc.RelativePath!))!;
        Assert.False(draft.Fields.ContainsKey("_status"));
        Assert.False(draft.Fields.ContainsKey("_outTo"));
    }

}
