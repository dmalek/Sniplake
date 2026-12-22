using Sniplake.Core.Maintenance;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class MaintenanceTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 10, 0, 0);

    private static Document Doc(string title, DocumentStatus status, int ageDays, string content = "text", bool expectReturn = false, string folder = "CRM/Plans")
    {
        var document = new Document
        {
            Title = title, FileName = title.ToLowerInvariant() + ".md", FolderPath = folder,
            Content = content, Updated = Now.AddDays(-ageDays),
        };
        DocumentStatusField.Set(document, status, status == DocumentStatus.Out ? new HandOff(null, null, expectReturn) : null);
        return document;
    }

    private static IReadOnlyDictionary<MaintenanceCategoryId, int> Days(int obsolete = 90, int outDays = 90, int done = 30) =>
        new Dictionary<MaintenanceCategoryId, int>
        {
            [MaintenanceCategoryId.Obsolete] = obsolete,
            [MaintenanceCategoryId.OutClosed] = outDays,
            [MaintenanceCategoryId.DoneOld] = done,
        };

    private static MaintenanceCategory Category(IReadOnlyList<MaintenanceCategory> list, MaintenanceCategoryId id) =>
        list.Single(c => c.Id == id);

    [Fact]
    public void Only_closed_or_done_documents_older_than_the_days_are_candidates()
    {
        var documents = new[]
        {
            Doc("OldObsolete", DocumentStatus.Obsolete, 100),
            Doc("NewObsolete", DocumentStatus.Obsolete, 10),
            Doc("OldOut", DocumentStatus.Out, 120),
            Doc("OutBack", DocumentStatus.Out, 120, expectReturn: true),
            Doc("OldDone", DocumentStatus.Done, 31),
            Doc("NewDone", DocumentStatus.Done, 5),
            Doc("OldDraft", DocumentStatus.Draft, 500),
            Doc("OldWorking", DocumentStatus.Editing, 500),
        };

        var result = MaintenanceCandidates.ForProject(documents, "CRM", Days(), Now, _ => false);

        Assert.Equal(["OldObsolete"], Category(result, MaintenanceCategoryId.Obsolete).Items.Select(i => i.Title));
        Assert.Equal(["OldOut"], Category(result, MaintenanceCategoryId.OutClosed).Items.Select(i => i.Title));
        Assert.Equal(["OldDone"], Category(result, MaintenanceCategoryId.DoneOld).Items.Select(i => i.Title));
    }

    [Fact]
    public void Other_projects_are_never_candidates()
    {
        var other = Doc("Other", DocumentStatus.Obsolete, 200, folder: "ERP/Plans");

        var result = MaintenanceCandidates.ForProject([other], "CRM", Days(), Now, _ => false);

        Assert.All(result, c => Assert.Empty(c.Items));
    }

    [Fact]
    public void Only_obsolete_and_out_are_ticked_by_default()
    {
        var result = MaintenanceCandidates.ForProject([], "CRM", Days(), Now, _ => false);

        Assert.Equal(
            [true, true, false],
            result.Select(c => c.SelectedByDefault));
        Assert.False(MaintenanceCandidates.SelectedByDefault(MaintenanceCategoryId.RecycleBin));
    }

    [Fact]
    public void A_missing_days_value_takes_the_default()
    {
        var documents = new[] { Doc("D", DocumentStatus.Done, 40) };

        var result = MaintenanceCandidates.ForProject(documents, "CRM", new Dictionary<MaintenanceCategoryId, int>(), Now, _ => false);

        Assert.Equal(MaintenanceCandidates.DefaultDoneDays, Category(result, MaintenanceCategoryId.DoneOld).Days);
        Assert.Single(Category(result, MaintenanceCategoryId.DoneOld).Items);
    }

    [Fact]
    public void Warnings_mark_sharing_and_incoming_links()
    {
        var shared = Doc("Shared", DocumentStatus.Done, 60);
        var linked = Doc("Linked", DocumentStatus.Done, 60);
        var clean = Doc("Clean", DocumentStatus.Done, 60, content: "- [x] a");
        var linker = Doc("Linker", DocumentStatus.Draft, 1, content: "see [it](linked.md)");

        var result = MaintenanceCandidates.ForProject(
            [shared, linked, clean, linker], "CRM", Days(), Now, path => path == "CRM/Plans/shared.md");

        var items = Category(result, MaintenanceCategoryId.DoneOld).Items.ToDictionary(i => i.Title);
        Assert.Equal(MaintenanceWarning.Shared, items["Shared"].Warnings);
        Assert.Equal(MaintenanceWarning.LinkedFrom, items["Linked"].Warnings);
        Assert.Equal(MaintenanceWarning.None, items["Clean"].Warnings);
    }

    [Fact]
    public void The_oldest_candidate_comes_first()
    {
        var documents = new[] { Doc("A", DocumentStatus.Done, 40), Doc("B", DocumentStatus.Done, 90) };

        var items = Category(MaintenanceCandidates.ForProject(documents, "CRM", Days(), Now, _ => false), MaintenanceCategoryId.DoneOld).Items;

        Assert.Equal(["B", "A"], items.Select(i => i.Title));
        Assert.Equal(90, items[0].AgeDays);
    }

    [Fact]
    public void The_bin_category_lists_items_deleted_at_least_that_many_days_ago()
    {
        var bin = new[]
        {
            new BinItem("a", "Old", "CRM/Plans/old.md", Now.AddDays(-40), "x"),
            new BinItem("b", "New", "CRM/Plans/new.md", Now.AddDays(-3), "y"),
            new BinItem("c", "NoDate", "CRM/Plans/nd.md", null, "z"),
        };

        var category = MaintenanceCandidates.ForBin(bin, 30, Now);

        var item = Assert.Single(category.Items);
        Assert.Equal("a", item.BinId);
        Assert.Equal(40, item.AgeDays);
    }

    // ---- MaintenanceService ----

    private sealed class Clock : TimeProvider
    {
        public DateTime Local { get; set; } = Now;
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
            var history = new ProjectHistory(() => Paths.Projects, false, _serializer, HistoryAuthorKind.User, Clock);
            Repository = new DocumentRepository(FolderPathResolver.ForProjects(Paths), _serializer, Clock, history: history);
            Bin = new ProjectRecycleBin(() => Paths.Projects, _serializer, Clock);
            Service = new MaintenanceService(Bin, Repository, history, Clock);
        }

        public Clock Clock { get; } = new();
        public RootFolderPaths Paths { get; }
        public DocumentRepository Repository { get; }
        public ProjectRecycleBin Bin { get; }
        public MaintenanceService Service { get; }

        public async Task<Document> SaveAsync(string title, DocumentStatus status, int ageDays)
        {
            Clock.Local = Now.AddDays(-ageDays);
            var document = new Document { FolderPath = "CRM/Plans", Title = title, Content = "text" };
            DocumentStatusField.Set(document, status);
            await Repository.SaveAsync(document);
            Clock.Local = Now;
            return document;
        }

        public string FullPath(string relative) => Path.Combine(Paths.Projects, relative.Replace('/', Path.DirectorySeparatorChar));

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Run_moves_qualifying_documents_to_the_bin_and_keeps_the_others()
    {
        using var f = new Fixture();
        var old = await f.SaveAsync("Old", DocumentStatus.Obsolete, 100);
        var fresh = await f.SaveAsync("Fresh", DocumentStatus.Obsolete, 5);

        var result = await f.Service.RunAsync(
            "CRM",
            [new(old.RelativePath!, MaintenanceCategoryId.Obsolete, 90), new(fresh.RelativePath!, MaintenanceCategoryId.Obsolete, 90)],
            permanent: false, [], 30);

        Assert.Equal(new MaintenanceResult(1, 0, 0, 1, 0), result);
        Assert.False(File.Exists(f.FullPath("CRM/Plans/old.md")));
        Assert.True(File.Exists(f.FullPath("CRM/Plans/fresh.md")));
        Assert.Single(await f.Bin.ListAsync("CRM"));
    }

    [Fact]
    public async Task Run_skips_a_document_whose_status_changed_since_the_list_was_made()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("Back", DocumentStatus.Editing, 200);

        var result = await f.Service.RunAsync(
            "CRM", [new(document.RelativePath!, MaintenanceCategoryId.Obsolete, 90)], permanent: false, [], 30);

        Assert.Equal(1, result.Skipped);
        Assert.True(File.Exists(f.FullPath("CRM/Plans/back.md")));
    }

    [Fact]
    public async Task Run_with_permanent_deletes_for_good_without_touching_the_bin()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("Gone", DocumentStatus.Done, 60);

        var result = await f.Service.RunAsync(
            "CRM", [new(document.RelativePath!, MaintenanceCategoryId.DoneOld, 30)], permanent: true, [], 30);

        Assert.Equal(1, result.Deleted);
        Assert.False(File.Exists(f.FullPath("CRM/Plans/gone.md")));
        Assert.Empty(await f.Bin.ListAsync("CRM"));
    }

    [Fact]
    public async Task Run_deletes_chosen_bin_items_older_than_the_days_for_good()
    {
        using var f = new Fixture();
        var oldDocument = await f.SaveAsync("Binned", DocumentStatus.Draft, 0);
        f.Clock.Local = Now.AddDays(-40);
        var oldItem = await f.Bin.TrashAsync(oldDocument.RelativePath!);
        f.Clock.Local = Now;
        var freshDocument = await f.SaveAsync("Recent", DocumentStatus.Draft, 0);
        var freshItem = await f.Bin.TrashAsync(freshDocument.RelativePath!);

        var result = await f.Service.RunAsync("CRM", [], permanent: false, [oldItem.BinId, freshItem.BinId], 30);

        Assert.Equal(1, result.BinDeleted);
        Assert.Equal(1, result.Skipped);
        var left = Assert.Single(await f.Bin.ListAsync("CRM"));
        Assert.Equal(freshItem.BinId, left.BinId);
    }

    // ---- McpHousekeeping ----

    [Fact]
    public void Housekeeping_finds_old_backups_and_deletes_only_inside_the_backup_folder()
    {
        using var temp = new TempDirectory();
        var settings = Path.Combine(temp.Path, "settings.json");
        var backups = Path.Combine(temp.Path, McpHousekeeping.BackupFolderName, "note");
        Directory.CreateDirectory(backups);
        var old = Path.Combine(backups, "old.md");
        var recent = Path.Combine(backups, "recent.md");
        File.WriteAllText(old, "a");
        File.WriteAllText(recent, "b");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-60));
        var outside = Path.Combine(temp.Path, "keep.md");
        File.WriteAllText(outside, "c");

        var found = McpHousekeeping.Find(settings, 30, DateTime.Now);
        var deleted = McpHousekeeping.DeleteBackups(settings, [.. found.BackupFiles, outside]);

        Assert.Equal([old], found.BackupFiles);
        Assert.Equal(1, deleted);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(outside));
    }
}
