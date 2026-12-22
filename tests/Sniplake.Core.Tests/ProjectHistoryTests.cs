using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectHistoryTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTime Local { get; set; } = new(2026, 11, 27, 10, 0, 0);
        public override DateTimeOffset GetUtcNow() => new(TimeZoneInfo.ConvertTimeToUtc(Local), TimeSpan.Zero);
    }

    private sealed class Author(string name) : IDocumentAuthor
    {
        public string Name { get; } = name;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();
        private readonly DocumentSerializer _serializer = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            Directory.CreateDirectory(ProjectFolder);
        }

        public Clock Clock { get; } = new();
        public RootFolderPaths Paths { get; }
        public string ProjectFolder => Path.Combine(Paths.Projects, "CRM");

        public DocumentRepository Repository(HistoryAuthorKind kind, string author) =>
            new(FolderPathResolver.ForProjects(Paths), _serializer, Clock, author: new Author(author),
                history: History(kind));

        public ProjectHistory History(HistoryAuthorKind kind) =>
            new(() => Paths.Projects, rootIsProject: false, _serializer, kind, Clock);

        public Task<IReadOnlyList<HistoryVersion>> VersionsAsync(Document document) =>
            History(HistoryAuthorKind.User).ListAsync(ProjectFolder, DocumentId.Get(document)!);

        public static Document NewDocument(string content) => new() { FolderPath = "CRM", Title = "Plan", Content = content };

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Save_KeepsAVersionInTheHiddenHistoryFolder()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("one");

        await f.Repository(HistoryAuthorKind.User, "Ana").SaveAsync(document);

        var version = Assert.Single(await f.VersionsAsync(document));
        Assert.Equal(HistoryAuthorKind.User, version.Kind);
        Assert.Equal("Ana", version.Author);
        Assert.Equal(Path.Combine(f.ProjectFolder, ".history"), Path.GetDirectoryName(version.FilePath));
        Assert.Equal("one", (await f.History(HistoryAuthorKind.User).ReadAsync(version)).Content);
    }

    [Fact]
    public async Task SavesByTheSamePersonWithinTenMinutes_AreOneVersion()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var document = Fixture.NewDocument("one");
        await repo.SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddMinutes(4);
        document.Content = "two";
        await repo.SaveAsync(document);

        var version = Assert.Single(await f.VersionsAsync(document));
        Assert.Equal("two", (await f.History(HistoryAuthorKind.User).ReadAsync(version)).Content);
    }

    [Fact]
    public async Task SaveAfterTenMinutes_AddsAVersion()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var document = Fixture.NewDocument("one");
        await repo.SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddMinutes(11);
        document.Content = "two";
        await repo.SaveAsync(document);

        Assert.Equal(2, (await f.VersionsAsync(document)).Count);
    }

    [Fact]
    public async Task McpSave_IsAlwaysItsOwnVersion_AndTheStateBeforeItIsKept()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("mine");
        await f.Repository(HistoryAuthorKind.User, "Ana").SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        var mcp = f.Repository(HistoryAuthorKind.Mcp, "Ana (via claude)");
        document.Content = "ai 1";
        await mcp.SaveAsync(document);
        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        document.Content = "ai 2";
        await mcp.SaveAsync(document);

        var versions = await f.VersionsAsync(document);
        Assert.Equal([HistoryAuthorKind.Mcp, HistoryAuthorKind.Mcp, HistoryAuthorKind.User], versions.Select(v => v.Kind).ToArray());
        Assert.Equal("mine", (await f.History(HistoryAuthorKind.User).ReadAsync(versions[2])).Content);
    }

    [Fact]
    public async Task PersonEditingRightAfterMcp_DoesNotReplaceTheMcpVersion()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("start");
        await f.Repository(HistoryAuthorKind.Mcp, "claude").SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        document.Content = "mine";
        await f.Repository(HistoryAuthorKind.User, "Ana").SaveAsync(document);

        Assert.Equal(2, (await f.VersionsAsync(document)).Count);
    }

    [Fact]
    public async Task ChangeMadeOutsideTheApp_IsKeptBeforeTheNextSave()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var document = Fixture.NewDocument("one");
        await repo.SaveAsync(document);

        var path = Path.Combine(f.ProjectFolder, document.FileName!);
        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path)).Replace("one", "edited by hand"));

        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        var reloaded = await repo.LoadAsync("CRM/" + document.FileName);
        reloaded!.Content = "two";
        await repo.SaveAsync(reloaded);

        var versions = await f.VersionsAsync(document);
        Assert.Contains(versions, v => v.Kind == HistoryAuthorKind.External);
        var external = versions.Single(v => v.Kind == HistoryAuthorKind.External);
        Assert.Contains("edited by hand", (await f.History(HistoryAuthorKind.User).ReadAsync(external)).Content);
    }

    [Fact]
    public async Task HistoryTurnedOff_RecordsNothing()
    {
        using var f = new Fixture();
        await new ProjectInfoService(f.Paths).SetFeaturesAsync("CRM", recycleBin: null, history: false);
        var document = Fixture.NewDocument("one");

        await f.Repository(HistoryAuthorKind.User, "Ana").SaveAsync(document);

        Assert.False(Directory.Exists(Path.Combine(f.ProjectFolder, ".history")));
    }

    [Fact]
    public async Task ProjectWithoutTheSwitchInItsFile_HasHistoryOn()
    {
        using var f = new Fixture();
        await File.WriteAllTextAsync(Path.Combine(f.ProjectFolder, ".sniplake-project.json"), """{ "name": "CRM", "kinds": null }""");

        Assert.True(await new ProjectInfoService(f.Paths).IsHistoryEnabledAsync("CRM"));
    }

    [Fact]
    public async Task SetFeatures_KeepsUnknownPropertiesAndKinds()
    {
        using var f = new Fixture();
        await File.WriteAllTextAsync(Path.Combine(f.ProjectFolder, ".sniplake-project.json"), """{ "name": "CRM", "future": 7 }""");

        await new ProjectInfoService(f.Paths).SetFeaturesAsync("CRM", recycleBin: false, history: null);

        var text = await File.ReadAllTextAsync(Path.Combine(f.ProjectFolder, ".sniplake-project.json"));
        Assert.Contains("\"future\": 7", text);
        Assert.Contains("\"recycleBin\": false", text);
        Assert.DoesNotContain("\"history\"", text);
    }

    [Fact]
    public async Task OldVersionsAndSurplusVersions_AreRemoved_ButNotTheNewest()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.Mcp, "claude");
        var document = Fixture.NewDocument("v0");
        await repo.SaveAsync(document);
        for (var i = 1; i <= ProjectHistory.MaxVersions + 5; i++)
        {
            f.Clock.Local = f.Clock.Local.AddMinutes(1);
            document.Content = "v" + i;
            await repo.SaveAsync(document);
        }

        var versions = await f.VersionsAsync(document);
        Assert.Equal(ProjectHistory.MaxVersions, versions.Count);
        Assert.Equal("v" + (ProjectHistory.MaxVersions + 5), (await f.History(HistoryAuthorKind.User).ReadAsync(versions[0])).Content);

        f.Clock.Local = f.Clock.Local.AddDays(91);
        document.Content = "late";
        await repo.SaveAsync(document);
        Assert.Single(await f.VersionsAsync(document));
    }

    [Fact]
    public async Task Restore_UsesSuppressMerge_SoTheStateItCameFromIsKept()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var document = Fixture.NewDocument("old");
        await repo.SaveAsync(document);
        var oldVersion = (await f.VersionsAsync(document)).Single();
        var oldText = await f.History(HistoryAuthorKind.User).ReadAsync(oldVersion);

        f.Clock.Local = f.Clock.Local.AddMinutes(11);
        document.Content = "new";
        await repo.SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        using (ProjectHistory.SuppressMerge())
        {
            document.Content = oldText.Content;
            await repo.SaveAsync(document);
        }

        var contents = new List<string>();
        foreach (var v in await f.VersionsAsync(document))
        {
            contents.Add((await f.History(HistoryAuthorKind.User).ReadAsync(v)).Content);
        }
        Assert.Equal(["old", "new", "old"], contents.AsEnumerable().Reverse().ToArray());
    }

    [Fact]
    public async Task RestoreAsync_PutsContentBack_KeepsBothStates_AndCanBeUndone()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var document = Fixture.NewDocument("old");
        await repo.SaveAsync(document);
        var old = (await f.VersionsAsync(document)).Single();

        f.Clock.Local = f.Clock.Local.AddMinutes(11);
        document.Content = "new";
        await repo.SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        await f.History(HistoryAuthorKind.User).RestoreAsync(repo, "CRM/" + document.FileName, old);

        Assert.Equal("old", (await repo.LoadAsync("CRM/" + document.FileName))!.Content);
        var versions = await f.VersionsAsync(document);
        Assert.Equal(3, versions.Count);
        var contents = new List<string>();
        foreach (var v in versions)
        {
            contents.Add((await f.History(HistoryAuthorKind.User).ReadAsync(v)).Content);
        }
        Assert.Equal(["old", "new", "old"], contents.AsEnumerable().Reverse().ToArray());

        // Undo: restoring the "new" version brings it back.
        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        await f.History(HistoryAuthorKind.User).RestoreAsync(repo, "CRM/" + document.FileName, versions[1]);
        Assert.Equal("new", (await repo.LoadAsync("CRM/" + document.FileName))!.Content);
        Assert.Equal(4, (await f.VersionsAsync(document)).Count);
    }

    private static async Task MoveDocAsync(Fixture f, Document document, string toFolder)
    {
        var from = Path.Combine(f.Paths.Projects, document.FolderPath.Replace('/', Path.DirectorySeparatorChar), document.FileName!);
        var folder = Path.Combine(f.Paths.Projects, toFolder.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(folder);
        File.Move(from, Path.Combine(folder, document.FileName!));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task MoveToAnotherProject_CarriesTheVersionsAlong_WhenTheTargetKeepsHistory()
    {
        using var f = new Fixture();
        Directory.CreateDirectory(Path.Combine(f.Paths.Projects, "ERP"));
        var repo = f.Repository(HistoryAuthorKind.Mcp, "claude");
        var document = Fixture.NewDocument("v0");
        await repo.SaveAsync(document);
        document.Content = "v1";
        await repo.SaveAsync(document);
        var history = f.History(HistoryAuthorKind.User);
        var oldPath = document.RelativePath!;

        Assert.Equal(0, await history.VersionsLostOnMoveAsync(oldPath, "ERP"));
        await MoveDocAsync(f, document, "ERP");
        var carried = await history.TransferAfterMoveAsync(oldPath, "ERP/" + document.FileName);

        Assert.Equal(2, carried);
        Assert.Empty(await history.ListAsync(f.ProjectFolder, DocumentId.Get(document)!));
        Assert.Equal(2, (await history.ListAsync(Path.Combine(f.Paths.Projects, "ERP"), DocumentId.Get(document)!)).Count);
    }

    [Fact]
    public async Task MoveToAProjectWithoutHistory_ReportsAndDropsTheVersions()
    {
        using var f = new Fixture();
        var erp = Path.Combine(f.Paths.Projects, "ERP");
        Directory.CreateDirectory(erp);
        await new ProjectInfoService(f.Paths).SetFeaturesAsync("ERP", recycleBin: null, history: false);
        var document = Fixture.NewDocument("v0");
        await f.Repository(HistoryAuthorKind.User, "Ana").SaveAsync(document);
        var history = f.History(HistoryAuthorKind.User);
        var oldPath = document.RelativePath!;

        Assert.Equal(1, await history.VersionsLostOnMoveAsync(oldPath, "ERP"));
        await MoveDocAsync(f, document, "ERP");
        Assert.Equal(0, await history.TransferAfterMoveAsync(oldPath, "ERP/" + document.FileName));

        Assert.Empty(await history.ListAsync(f.ProjectFolder, DocumentId.Get(document)!));
        Assert.Empty(await history.ListAsync(erp, DocumentId.Get(document)!));
    }

    [Fact]
    public async Task MoveWithinTheSameProject_ChangesNothing()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("v0");
        await f.Repository(HistoryAuthorKind.User, "Ana").SaveAsync(document);
        var history = f.History(HistoryAuthorKind.User);

        Assert.Equal(0, await history.VersionsLostOnMoveAsync(document.RelativePath!, "CRM/Other"));
        Assert.Equal(0, await history.TransferAfterMoveAsync(document.RelativePath!, "CRM/Other/" + document.FileName));
        Assert.Single(await history.ListAsync(f.ProjectFolder, DocumentId.Get(document)!));
    }

    [Fact]
    public async Task MovingAFolder_FollowsEveryDocumentInIt()
    {
        using var f = new Fixture();
        var erp = Path.Combine(f.Paths.Projects, "ERP");
        Directory.CreateDirectory(erp);
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var a = new Document { FolderPath = "CRM/Old", Title = "A", Content = "a" };
        var b = new Document { FolderPath = "CRM/Old/Sub", Title = "B", Content = "b" };
        await repo.SaveAsync(a);
        await repo.SaveAsync(b);
        var history = f.History(HistoryAuthorKind.User);

        Directory.Move(Path.Combine(f.ProjectFolder, "Old"), Path.Combine(erp, "Old"));
        Assert.Equal(2, await history.TransferAfterMoveAsync("CRM/Old", "ERP/Old"));

        Assert.Single(await history.ListAsync(erp, DocumentId.Get(a)!));
        Assert.Single(await history.ListAsync(erp, DocumentId.Get(b)!));
        Assert.Equal(0, ProjectHistory.CountVersions(f.ProjectFolder));
    }

    [Fact]
    public async Task VersionFiles_AreNamedByDocumentIdAndUtcTime_AndSortByTime()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.Mcp, "claude");
        var document = Fixture.NewDocument("v0");
        await repo.SaveAsync(document);
        f.Clock.Local = f.Clock.Local.AddMinutes(1);
        document.Content = "v1";
        await repo.SaveAsync(document);

        var names = Directory.GetFiles(Path.Combine(f.ProjectFolder, ".history")).Select(Path.GetFileName).Order().ToArray();

        Assert.Equal(2, names.Length);
        Assert.All(names, n => Assert.Matches($"^{DocumentId.Get(document)}_\\d{{8}}T\\d{{9}}\\.md$", n!));
        var listed = await f.VersionsAsync(document);
        Assert.Equal(names[1], listed[0].VersionId + ".md"); // newest first
        Assert.Equal(names[0], listed[1].VersionId + ".md");
    }

    [Fact]
    public async Task DocumentWhoseIdStartsWithAnothers_IsNotMixedUp()
    {
        using var f = new Fixture();
        var history = f.History(HistoryAuthorKind.User);
        var folder = Path.Combine(f.ProjectFolder, ".history");
        Directory.CreateDirectory(folder);
        string Doc(string id) => $"---\n_title: T\n_id: {id}\n_updated: 2026-11-27T10:00:00\n---\nbody";
        await File.WriteAllTextAsync(Path.Combine(folder, "abc_20261127T100000000.md"), Doc("abc"));
        await File.WriteAllTextAsync(Path.Combine(folder, "abc_def_20261127T100000000.md"), Doc("abc_def"));

        Assert.Single(await history.ListAsync(f.ProjectFolder, "abc"));
        Assert.Single(await history.ListAsync(f.ProjectFolder, "abc_def"));
        await history.DeleteVersionsOfAsync(f.ProjectFolder, "abc");
        Assert.Empty(await history.ListAsync(f.ProjectFolder, "abc"));
        Assert.Single(await history.ListAsync(f.ProjectFolder, "abc_def"));
    }

    [Fact]
    public async Task MergedSave_ReplacesTheFileWithOneNamedByTheNewTime()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Ana");
        var document = Fixture.NewDocument("one");
        await repo.SaveAsync(document);
        var before = Directory.GetFiles(Path.Combine(f.ProjectFolder, ".history")).Single();

        f.Clock.Local = f.Clock.Local.AddMinutes(4);
        document.Content = "two";
        await repo.SaveAsync(document);

        var after = Directory.GetFiles(Path.Combine(f.ProjectFolder, ".history")).Single();
        Assert.NotEqual(before, after);
    }
}
