using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentRepositoryMoveRenameTests
{
    private static (DocumentRepository Repo, string Documents, TempDirectory Temp) Create()
    {
        var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        return (new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer()), TestFolders.DocumentsPath(paths), temp);
    }

    [Fact]
    public async Task Move_PutsFileInNewFolder_CreatingIt_AndUpdatesTheDocument()
    {
        var (repo, documents, temp) = Create();
        using var _ = temp;
        var document = new Document { Title = "Upit", FolderPath = "A", Content = "x" };
        document.Fields["projekt"] = "Alpha";
        await repo.SaveAsync(document);

        await repo.MoveAsync(document, "B/Duboko");

        Assert.Equal("B/Duboko/upit.md", document.RelativePath);
        Assert.False(File.Exists(Path.Combine(documents, "A", "upit.md")));
        var loaded = (await repo.LoadAsync("B/Duboko/upit.md"))!;
        Assert.Equal("Alpha", loaded.Fields["projekt"]);
        await repo.SaveAsync(document); // the moved document can still be saved without a conflict
    }

    [Fact]
    public async Task Move_NameTakenInTarget_GetsANumber()
    {
        var (repo, _, temp) = Create();
        using var _ = temp;
        var first = new Document { Title = "Isto", FolderPath = "A" };
        var second = new Document { Title = "Isto", FolderPath = "B" };
        await repo.SaveAsync(first);
        await repo.SaveAsync(second);

        await repo.MoveAsync(first, "B");

        Assert.Equal("B/isto-2.md", first.RelativePath);
        Assert.NotNull(await repo.LoadAsync("B/isto.md"));
    }

    [Fact]
    public async Task Move_ToSameFolder_ChangesNothing()
    {
        var (repo, _, temp) = Create();
        using var _ = temp;
        var document = new Document { Title = "Isto", FolderPath = "A" };
        await repo.SaveAsync(document);

        await repo.MoveAsync(document, "A");

        Assert.Equal("A/isto.md", document.RelativePath);
    }

    [Fact]
    public async Task Move_OutsideDocuments_IsRejected()
    {
        var (repo, _, temp) = Create();
        using var _ = temp;
        var document = new Document { Title = "T" };
        await repo.SaveAsync(document);

        await Assert.ThrowsAsync<ArgumentException>(() => repo.MoveAsync(document, "../izvan"));
    }

    [Fact]
    public async Task Rename_ChangesTitleAndFileName_KeepsContentAndFields()
    {
        var (repo, documents, temp) = Create();
        using var _ = temp;
        var document = new Document { Title = "Stari naslov", FolderPath = "A", Content = "tekst" };
        document.Fields["projekt"] = "Alpha";
        await repo.SaveAsync(document);

        await repo.RenameAsync(document, "  Novi naslov ");

        Assert.Equal("A/novi-naslov.md", document.RelativePath);
        Assert.False(File.Exists(Path.Combine(documents, "A", "stari-naslov.md")));
        var loaded = (await repo.LoadAsync("A/novi-naslov.md"))!;
        Assert.Equal("Novi naslov", loaded.Title);
        Assert.Equal("tekst", loaded.Content);
        Assert.Equal("Alpha", loaded.Fields["projekt"]);
        await repo.SaveAsync(document); // no conflict after renaming
    }

    [Fact]
    public async Task Rename_NameTaken_GetsANumber_AndSameSlugKeepsTheFile()
    {
        var (repo, _, temp) = Create();
        using var _ = temp;
        var a = new Document { Title = "Prvi" };
        var b = new Document { Title = "Drugi" };
        await repo.SaveAsync(a);
        await repo.SaveAsync(b);

        await repo.RenameAsync(b, "Prvi");
        Assert.Equal("prvi-2.md", b.FileName);

        await repo.RenameAsync(a, "PRVI!"); // same slug as before: the file keeps its name
        Assert.Equal("prvi.md", a.FileName);
        Assert.Equal("PRVI!", (await repo.LoadAsync("prvi.md"))!.Title);
    }

    [Fact]
    public async Task Rename_ExternalChange_IsAConflict_AndNothingChanges()
    {
        var (repo, documents, temp) = Create();
        using var _ = temp;
        var document = new Document { Title = "Naslov", Content = "moje" };
        await repo.SaveAsync(document);
        var path = Path.Combine(documents, "naslov.md");
        File.WriteAllText(path, "---\n_title: Naslov\n---\nvanjsko");
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));

        await Assert.ThrowsAsync<DocumentConflictException>(() => repo.RenameAsync(document, "Drugo"));

        Assert.True(File.Exists(path));
        Assert.Contains("vanjsko", File.ReadAllText(path));
    }
}
