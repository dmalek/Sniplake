using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectRecycleBinTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTime Local { get; set; } = new(2026, 11, 27, 10, 0, 0);
        public override DateTimeOffset GetUtcNow() => new(TimeZoneInfo.ConvertTimeToUtc(Local), TimeSpan.Zero);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();
        private readonly DocumentSerializer _serializer = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            Directory.CreateDirectory(Path.Combine(Paths.Projects, "CRM"));
            Repository = new DocumentRepository(
                FolderPathResolver.ForProjects(Paths), _serializer, Clock,
                history: new ProjectHistory(() => Paths.Projects, false, _serializer, HistoryAuthorKind.User, Clock));
            Bin = new ProjectRecycleBin(() => Paths.Projects, _serializer, Clock);
        }

        public Clock Clock { get; } = new();
        public RootFolderPaths Paths { get; }
        public DocumentRepository Repository { get; }
        public ProjectRecycleBin Bin { get; }

        public async Task<Document> SaveAsync(string folder, string title, string content = "text")
        {
            var document = new Document { FolderPath = folder, Title = title, Content = content, Flagged = true, Tags = ["x"] };
            await Repository.SaveAsync(document);
            return document;
        }

        public string FullPath(string relative) => Path.Combine(Paths.Projects, relative.Replace('/', Path.DirectorySeparatorChar));

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Trash_MovesTheDocumentToTheHiddenBin_WithLocationAndDate()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("CRM/Plans", "Plan");

        var item = await f.Bin.TrashAsync(document.RelativePath!.Insert(0, string.Empty));

        Assert.False(File.Exists(f.FullPath("CRM/Plans/plan.md")));
        Assert.Equal(Path.Combine(f.FullPath("CRM"), ".recycle-bin"), Path.GetDirectoryName(item.FilePath));
        var listed = Assert.Single(await f.Bin.ListAsync("CRM"));
        Assert.Equal("CRM/Plans/plan.md", listed.Location);
        Assert.Equal(f.Clock.Local, listed.DeletedAt);
        Assert.Equal("Plan", listed.Title);
    }

    [Fact]
    public async Task ReadContent_GivesTheTextOfTheDeletedDocument_AndNullWhenTheFileIsGone()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("CRM/Plans", "Plan", "the plan text");
        var item = await f.Bin.TrashAsync(document.RelativePath!);

        Assert.Contains("the plan text", await f.Bin.ReadContentAsync(item));

        File.Delete(item.FilePath);
        Assert.Null(await f.Bin.ReadContentAsync(item));
    }

    [Fact]
    public async Task Trashed_IsNotInTheIndexOrTheLoadedDocuments()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("CRM", "Plan");
        await f.Bin.TrashAsync(document.RelativePath!);

        Assert.Empty((await f.Repository.LoadAllAsync()).Documents);
    }

    [Fact]
    public async Task Restore_PutsItBack_KeepsFlagTagsAndHistory_AndRemovesBinFields()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("CRM/Plans", "Plan");
        var id = DocumentId.Get(document)!;
        var item = await f.Bin.TrashAsync(document.RelativePath!);

        var restored = await f.Bin.RestoreAsync(item);

        Assert.Equal("CRM/Plans/plan.md", restored);
        var back = (await f.Repository.LoadAsync(restored))!;
        Assert.Equal(id, DocumentId.Get(back));
        Assert.True(back.Flagged);
        Assert.Equal(["x"], back.Tags);
        Assert.Null(back.Location);
        Assert.False(back.Fields.ContainsKey(DocumentHeaderKeys.DeletedAt));
        Assert.Empty(await f.Bin.ListAsync("CRM"));
        var versions = await new ProjectHistory(() => f.Paths.Projects, false, new DocumentSerializer(), HistoryAuthorKind.User)
            .ListAsync(f.FullPath("CRM"), id);
        Assert.NotEmpty(versions); // the history stayed while the document was in the bin
    }

    [Fact]
    public async Task Restore_RecreatesMissingFolders()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("CRM/Plans/Deep", "Plan");
        var item = await f.Bin.TrashAsync(document.RelativePath!);
        Directory.Delete(f.FullPath("CRM/Plans"), recursive: true);

        var restored = await f.Bin.RestoreAsync(item);

        Assert.True(File.Exists(f.FullPath(restored)));
        Assert.Equal("CRM/Plans/Deep/plan.md", restored);
    }

    [Fact]
    public async Task Restore_WhenThePlaceIsTaken_AddsTheSuffix_AndNeverOverwrites()
    {
        using var f = new Fixture();
        var first = await f.SaveAsync("CRM", "Plan", "deleted one");
        var item = await f.Bin.TrashAsync(first.RelativePath!);
        await f.SaveAsync("CRM", "Plan", "new one in its place");

        var restored = await f.Bin.RestoreAsync(item);

        Assert.Equal("CRM/plan (restored).md", restored);
        Assert.Equal("new one in its place", (await f.Repository.LoadAsync("CRM/plan.md"))!.Content);
        Assert.Equal("deleted one", (await f.Repository.LoadAsync(restored))!.Content);
    }

    [Fact]
    public async Task TrashFolder_GivesOneItemPerDocument_IncludingSubfolders()
    {
        using var f = new Fixture();
        await f.SaveAsync("CRM/Old", "A");
        await f.SaveAsync("CRM/Old", "B");
        await f.SaveAsync("CRM/Old/Sub", "C");
        await f.SaveAsync("CRM/Keep", "D");

        var trashed = await f.Bin.TrashFolderAsync("CRM/Old");

        Assert.Equal(3, trashed.Count);
        Assert.Equal(3, f.Bin.Count("CRM"));
        Assert.True(File.Exists(f.FullPath("CRM/Keep/d.md")));
    }

    [Fact]
    public async Task DeletePermanently_RemovesTheItemAndItsVersions()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("CRM", "Plan");
        var id = DocumentId.Get(document)!;
        var item = await f.Bin.TrashAsync(document.RelativePath!);

        await f.Bin.DeletePermanentlyAsync(item);

        Assert.Empty(await f.Bin.ListAsync("CRM"));
        Assert.Empty(await new ProjectHistory(() => f.Paths.Projects, false, new DocumentSerializer(), HistoryAuthorKind.User)
            .ListAsync(f.FullPath("CRM"), id));
    }

    [Fact]
    public async Task Empty_RemovesEverything()
    {
        using var f = new Fixture();
        await f.Bin.TrashAsync((await f.SaveAsync("CRM", "A")).RelativePath!);
        await f.Bin.TrashAsync((await f.SaveAsync("CRM", "B")).RelativePath!);

        Assert.Equal(2, await f.Bin.EmptyAsync("CRM"));
        Assert.Equal(0, f.Bin.Count("CRM"));
    }

    [Fact]
    public async Task PurgeExpired_RemovesOnlyOldItems_AndNothingWhenNever()
    {
        using var f = new Fixture();
        await f.Bin.TrashAsync((await f.SaveAsync("CRM", "Old")).RelativePath!);
        f.Clock.Local = f.Clock.Local.AddDays(20);
        await f.Bin.TrashAsync((await f.SaveAsync("CRM", "Recent")).RelativePath!);
        f.Clock.Local = f.Clock.Local.AddDays(15); // Old is 35 days in the bin, Recent 15

        Assert.Equal(0, await f.Bin.PurgeExpiredAsync("CRM", days: 0));
        Assert.Equal(1, await f.Bin.PurgeExpiredAsync("CRM", days: 30));

        Assert.Equal("Recent", Assert.Single(await f.Bin.ListAsync("CRM")).Title);
    }

    [Fact]
    public async Task IsEnabled_FollowsTheSwitchInProjectJson_DefaultOn()
    {
        using var f = new Fixture();
        Assert.True(await f.Bin.IsEnabledAsync("CRM/a.md"));

        await new ProjectInfoService(f.Paths).SetFeaturesAsync("CRM", recycleBin: false, history: null);

        Assert.False(await f.Bin.IsEnabledAsync("CRM/a.md"));
        Assert.False(await f.Bin.IsEnabledAsync("loose.md")); // not in a project
    }

    [Fact]
    public async Task CountContents_CountsDocumentsFoldersVersionsAndBinItems_AndHiddenFoldersAreNotDocuments()
    {
        using var f = new Fixture();
        await f.SaveAsync("CRM/Plans", "A");
        await f.SaveAsync("CRM/Plans/Sub", "B");
        var gone = await f.SaveAsync("CRM", "C");
        await f.Bin.TrashAsync(gone.RelativePath!);

        var contents = new ProjectInfoService(f.Paths).CountContents("CRM");

        Assert.Equal(2, contents.Documents);
        Assert.Equal(2, contents.Folders); // Plans, Plans/Sub; .history and .recycle-bin are not counted
        Assert.Equal(3, contents.HistoryVersions);
        Assert.Equal(1, contents.BinItems);
    }

    [Fact]
    public async Task DeletingAProject_RemovesFoldersHistoryAndBin()
    {
        using var f = new Fixture();
        await f.SaveAsync("CRM/Plans", "A");
        await f.Bin.TrashAsync((await f.SaveAsync("CRM", "C")).RelativePath!);
        var service = new DocumentFolderService(FolderPathResolver.ForProjects(f.Paths), new FolderTemplateAssignments(f.Paths));

        await service.DeleteAsync("CRM", deleteContents: true);

        Assert.False(Directory.Exists(f.FullPath("CRM")));
    }
}
