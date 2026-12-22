using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectStatusesTests
{
    private static ProjectInfo With(params string[] statuses) => new("P") { Statuses = [.. statuses] };

    [Fact]
    public void Without_a_choice_every_status_is_used_and_draft_is_the_default()
    {
        Assert.Equal(ProjectStatuses.All, ProjectStatuses.EnabledOf(null));
        Assert.Equal(ProjectStatuses.All, ProjectStatuses.EnabledOf(new ProjectInfo("P")));
        Assert.Equal(DocumentStatus.Draft, ProjectStatuses.DefaultOf(null));
    }

    [Fact]
    public void Editing_and_done_are_always_used_whatever_the_file_says()
    {
        var enabled = ProjectStatuses.EnabledOf(With("out", "nonsense"));

        Assert.Equal([DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out], enabled);
        Assert.Equal([DocumentStatus.Editing, DocumentStatus.Done], ProjectStatuses.EnabledOf(With()));
    }

    [Fact]
    public void A_new_document_starts_with_the_first_status_that_is_on()
    {
        Assert.Equal(DocumentStatus.Draft, ProjectStatuses.DefaultOf(With("draft", "obsolete")));
        Assert.Equal(DocumentStatus.Editing, ProjectStatuses.DefaultOf(With("obsolete")));
    }

    [Fact]
    public void ToSetting_stores_nothing_when_all_are_on_and_always_keeps_editing_and_done()
    {
        Assert.Null(ProjectStatuses.ToSetting(ProjectStatuses.All));
        Assert.Equal(["editing", "done"], ProjectStatuses.ToSetting([]));
        Assert.Equal(["editing", "done", "out"], ProjectStatuses.ToSetting([DocumentStatus.Out]));
    }

    [Fact]
    public void ApplyDefault_writes_the_status_only_when_it_is_not_draft()
    {
        var draftProject = new Document();
        var noDraftProject = new Document();

        ProjectStatuses.ApplyDefault(draftProject, null);
        ProjectStatuses.ApplyDefault(noDraftProject, With("out"));

        Assert.False(draftProject.Fields.ContainsKey(DocumentStatusField.FieldName));
        Assert.Equal(DocumentStatus.Editing, DocumentStatusField.Get(noDraftProject));
    }

    [Theory]
    [InlineData("CRM", "CRM")]
    [InlineData("CRM/Plans/x", "CRM")]
    [InlineData("", null)]
    public void ProjectOf_is_the_first_segment(string folder, string? expected) =>
        Assert.Equal(expected, ProjectStatuses.ProjectOf(folder));

    [Fact]
    public void The_board_has_no_column_for_a_status_the_project_does_not_use()
    {
        var columns = ProjectBoard.ForKind([], "P", With("out"), DocumentKind.Note);

        Assert.Equal([DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out], columns.Select(c => c.Status!.Value));
    }

    [Fact]
    public void The_out_process_is_left_out_of_the_counts_when_out_is_off()
    {
        var withOut = ProjectDocumentCounts.ByProcess([], "P", With("out"));
        var withoutOut = ProjectDocumentCounts.ByProcess([], "P", With("obsolete"));

        Assert.Contains(withOut, p => p.Kind is null);
        Assert.DoesNotContain(withoutOut, p => p.Kind is null);
    }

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
            var repository = new DocumentRepository(resolver, serializer);
            var folders = new DocumentFolderService(resolver, assignments);
            Index = new DocumentIndex(repository);
            Documents = new DocumentService(templates, repository, folders, Index, projectInfo: Info);
        }

        public RootFolderPaths Paths { get; }
        public ProjectInfoService Info { get; }
        public DocumentIndex Index { get; }
        public DocumentService Documents { get; }

        public Task CreateProjectAsync(string name, string description = "")
        {
            Directory.CreateDirectory(Path.Combine(Paths.Projects, name));
            return Info.SetAsync(name, new ProjectInfo(name, description));
        }

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task SetStatuses_is_saved_with_the_rest_of_the_file_and_all_on_stores_nothing()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync("P", "opis");

        await f.Info.SetStatusesAsync("P", [DocumentStatus.Obsolete]);
        var saved = await f.Info.GetAsync("P");
        Assert.Equal("opis", saved.Description);
        Assert.Equal([DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Obsolete], ProjectStatuses.EnabledOf(saved));

        await f.Info.SetStatusesAsync("P", ProjectStatuses.All);
        Assert.Null((await f.Info.GetAsync("P")).Statuses);
    }

    [Fact]
    public async Task A_document_created_in_a_project_without_draft_starts_as_editing()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync("P");
        await f.Info.SetStatusesAsync("P", [DocumentStatus.Out, DocumentStatus.Obsolete]);
        await f.CreateProjectAsync("Q");

        var noDraft = await f.Documents.CreateAsync("P/Notes", "A");
        var withDraft = await f.Documents.CreateAsync("Q/Notes", "B");

        Assert.Equal(DocumentStatus.Editing, DocumentStatusField.Get(noDraft));
        Assert.True(noDraft.Fields.ContainsKey(DocumentStatusField.FieldName));
        Assert.False(withDraft.Fields.ContainsKey(DocumentStatusField.FieldName));
    }

    [Fact]
    public async Task The_source_follows_a_change_of_the_file()
    {
        using var f = new Fixture();
        await f.CreateProjectAsync("P");
        var source = new ProjectStatusSource(f.Paths);
        Assert.Equal(ProjectStatuses.All, source.EnabledOf("P"));

        await f.Info.SetStatusesAsync("P", []);
        File.SetLastWriteTimeUtc(Path.Combine(f.Paths.Projects, "P", ProjectInfoFile.FileName), DateTime.UtcNow.AddMinutes(1));

        Assert.Equal([DocumentStatus.Editing, DocumentStatus.Done], source.EnabledOf("P"));
        Assert.Equal(DocumentStatus.Editing, source.DefaultOf("P"));
        Assert.Equal(ProjectStatuses.All, source.EnabledOf("Unknown"));
    }
}
