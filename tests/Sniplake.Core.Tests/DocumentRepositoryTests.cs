using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentRepositoryTests
{
    private static DocumentRepository Create(TempDirectory temp, TimeProvider? time = null)
    {
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        return new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer(), time);
    }

    private static string DocumentsPath(TempDirectory temp, params string[] parts) =>
        Path.Combine(new[] { temp.Path, TestFolders.FolderName }.Concat(parts).ToArray());

    private sealed class FixedTime(DateTime local) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Local;
    }

    [Fact]
    public async Task Save_NewDocument_CreatesFileNamedFromTitleAndSetsDates()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp, new FixedTime(new DateTime(2026, 11, 6, 10, 15, 0)));
        var document = new Document { Title = "Pronađi duplikate", FolderPath = "SQL/MSSQL", Content = "SELECT 1;" };

        await repo.SaveAsync(document);

        Assert.Equal("pronadji-duplikate.md", document.FileName);
        Assert.Equal("SQL/MSSQL/pronadji-duplikate.md", document.RelativePath);
        Assert.Equal(new DateTime(2026, 11, 6, 10, 15, 0), document.Created);
        Assert.True(File.Exists(DocumentsPath(temp, "SQL", "MSSQL", "pronadji-duplikate.md")));
    }

    [Fact]
    public async Task Save_SameTitleTwice_NumbersFileNames()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var a = new Document { Title = "Isto" };
        var b = new Document { Title = "Isto" };
        var c = new Document { Title = "Isto" };

        await repo.SaveAsync(a);
        await repo.SaveAsync(b);
        await repo.SaveAsync(c);

        Assert.Equal(new[] { "isto.md", "isto-2.md", "isto-3.md" }, new[] { a.FileName, b.FileName, c.FileName });
    }

    [Fact]
    public async Task Save_ExistingDocument_OverwritesSameFileAndKeepsCreated()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var document = new Document { Title = "Prvi naslov", Content = "v1" };
        await repo.SaveAsync(document);
        var created = document.Created;

        document.Title = "Promijenjen naslov";
        document.Content = "v2";
        await repo.SaveAsync(document);

        Assert.Equal("prvi-naslov.md", document.FileName); // the file name does not follow later title changes
        Assert.Equal(created, document.Created);
        Assert.Single(Directory.GetFiles(DocumentsPath(temp)));
        var loaded = await repo.LoadAsync("prvi-naslov.md");
        Assert.Equal("Promijenjen naslov", loaded!.Title);
        Assert.Equal("v2", loaded.Content);
    }

    [Fact]
    public async Task LoadAll_ReadsNestedFoldersAndPreservesUnknownFieldsAfterResave()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(DocumentsPath(temp, "C#", "Async"));
        await File.WriteAllTextAsync(DocumentsPath(temp, "C#", "Async", "retry.md"),
            "---\n_title: Retry\n_tags: [async]\nmojepolje: vrijednost\nlista: [a, b]\n---\n\nkod");
        await File.WriteAllTextAsync(DocumentsPath(temp, "top.md"), "no header at all");
        var repo = Create(temp);

        var result = await repo.LoadAllAsync();

        Assert.Empty(result.Errors);
        Assert.Equal(new[] { "C#/Async/retry.md", "top.md" }, result.Documents.Select(n => n.RelativePath));
        var retry = result.Documents[0];
        Assert.Equal("C#/Async", retry.FolderPath);

        await repo.SaveAsync(retry);
        var reloaded = (await repo.LoadAsync("C#/Async/retry.md"))!;
        Assert.Equal("vrijednost", reloaded.Fields["mojepolje"]);
        Assert.Equal(new object?[] { "a", "b" }, ((IEnumerable<object?>)reloaded.Fields["lista"]!).ToArray());
        Assert.Equal("kod", reloaded.Content);
        Assert.Equal("top", result.Documents[1].Title);
    }

    [Fact]
    public async Task Save_KeepsFieldsTheAppNoLongerUses()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var document = new Document { Title = "Stari", Content = "- [x] a\n- [ ] b" };
        document.Fields["progress"] = 50L;
        document.Fields["host"] = "db01";
        document.Fields["_default"] = "host";
        document.Fields["_fields"] = new Dictionary<object, object?> { ["host"] = new Dictionary<object, object?> { ["type"] = "text" } };
        await repo.SaveAsync(document);

        var loaded = (await repo.LoadAsync(document.RelativePath!))!;
        loaded.Content += "\n- [x] c";
        await repo.SaveAsync(loaded);
        var again = (await repo.LoadAsync(document.RelativePath!))!;

        Assert.Equal(50L, Convert.ToInt64(again.Fields["progress"])); // no longer recalculated
        Assert.Equal("db01", again.Fields["host"]);
        Assert.Equal("host", again.Fields["_default"]);
        Assert.True(again.Fields.ContainsKey("_fields"));
    }

    [Fact]
    public async Task LoadAll_InvalidDocument_IsReportedAndOthersStillLoad()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(DocumentsPath(temp));
        await File.WriteAllTextAsync(DocumentsPath(temp, "broken.md"), "---\n_title: [oops\n---\nbody");
        await File.WriteAllTextAsync(DocumentsPath(temp, "fine.md"), "fine");

        var result = await Create(temp).LoadAllAsync();

        Assert.Equal("fine.md", Assert.Single(result.Documents).RelativePath);
        Assert.Equal("broken.md", Assert.Single(result.Errors).RelativePath);
    }

    [Fact]
    public async Task LoadAll_MissingDocumentsFolder_ReturnsEmpty()
    {
        using var temp = new TempDirectory();

        var result = await Create(temp).LoadAllAsync();

        Assert.Empty(result.Documents);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task Load_MissingFile_ReturnsNull()
    {
        using var temp = new TempDirectory();

        Assert.Null(await Create(temp).LoadAsync("nope.md"));
    }

    [Fact]
    public async Task Delete_RemovesFile_AndToleratesMissingFile()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var document = new Document { Title = "Za brisanje" };
        await repo.SaveAsync(document);

        await repo.DeleteAsync(document);
        await repo.DeleteAsync(document);

        Assert.Empty(Directory.GetFiles(DocumentsPath(temp)));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("..\\..\\escape")]
    [InlineData("a/../../escape")]
    public async Task Save_FolderOutsideDocuments_IsRejected(string folder)
    {
        using var temp = new TempDirectory();
        var document = new Document { Title = "x", FolderPath = folder };

        await Assert.ThrowsAsync<ArgumentException>(() => Create(temp).SaveAsync(document));
    }

    [Fact]
    public async Task Load_PathOutsideDocuments_IsRejected()
    {
        using var temp = new TempDirectory();

        await Assert.ThrowsAsync<ArgumentException>(() => Create(temp).LoadAsync("../secret.md"));
    }
}

public class DocumentRepositoryConflictTests
{
    private static DocumentRepository Create(TempDirectory temp)
    {
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        return new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
    }

    private static void Touch(string path, string text)
    {
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5)); // an unmistakably newer time
    }

    [Fact]
    public async Task SavingTwiceInARow_IsNotAConflict()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var document = new Document { Title = "T", Content = "v1" };
        await repo.SaveAsync(document);

        document.Content = "v2";
        await repo.SaveAsync(document);
        document.Content = "v3";
        await repo.SaveAsync(document);

        Assert.Equal("v3", (await repo.LoadAsync(document.RelativePath!))!.Content);
    }

    [Fact]
    public async Task ExternalChange_BlocksSave_UntilOverwriteIsRequested()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var document = new Document { Title = "T", Content = "mine" };
        await repo.SaveAsync(document);
        var path = Path.Combine(temp.Path, TestFolders.FolderName, document.FileName!);

        Touch(path, "---\n_title: T\n---\nexternal edit");
        document.Content = "my later edit";

        await Assert.ThrowsAsync<DocumentConflictException>(() => repo.SaveAsync(document));
        Assert.Contains("external edit", await File.ReadAllTextAsync(path)); // nothing was overwritten

        await repo.SaveAsync(document, overwriteExternalChanges: true);
        Assert.Equal("my later edit", (await repo.LoadAsync(document.RelativePath!))!.Content);
        await repo.SaveAsync(document); // after overwriting, saving works normally again
    }

    [Fact]
    public async Task LoadedDocument_RemembersFileTime_AndDetectsLaterExternalChange()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var original = new Document { Title = "T", Content = "x" };
        await repo.SaveAsync(original);

        var loaded = (await repo.LoadAsync(original.RelativePath!))!;
        Assert.NotNull(loaded.FileLastWriteUtc);
        await repo.SaveAsync(loaded); // unchanged file: fine

        Touch(Path.Combine(temp.Path, TestFolders.FolderName, original.FileName!), "---\n_title: T\n---\nchanged");
        await Assert.ThrowsAsync<DocumentConflictException>(() => repo.SaveAsync(loaded));
    }

    [Fact]
    public async Task FileDeletedExternally_SaveRecreatesIt()
    {
        using var temp = new TempDirectory();
        var repo = Create(temp);
        var document = new Document { Title = "T", Content = "x" };
        await repo.SaveAsync(document);
        File.Delete(Path.Combine(temp.Path, TestFolders.FolderName, document.FileName!));

        await repo.SaveAsync(document);

        Assert.NotNull(await repo.LoadAsync(document.RelativePath!));
    }
}
