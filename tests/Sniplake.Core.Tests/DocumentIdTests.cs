using Sniplake.Core.Search;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentIdTests
{
    [Fact]
    public void Ensure_GivesAGuidOnce_AndPutsItFirstAmongTheFields()
    {
        var document = new Document { Title = "T" };
        document.Fields["host"] = "x";

        var first = DocumentId.Ensure(document);
        var second = DocumentId.Ensure(document);

        Assert.True(Guid.TryParse(first, out _));
        Assert.Equal(first, second);
        Assert.Equal(["_id", "host"], document.Fields.Keys);
    }

    [Fact]
    public void Ensure_ReplacesAnEmptyId()
    {
        var document = new Document { Title = "T" };
        document.Fields["_id"] = "  ";

        var id = DocumentId.Ensure(document);

        Assert.Equal(id, DocumentId.Get(document));
        Assert.Single(document.Fields);
    }

    [Fact]
    public void Renew_GivesADifferentId()
    {
        var document = new Document { Title = "T" };
        var old = DocumentId.Ensure(document);

        Assert.NotEqual(old, DocumentId.Renew(document));
    }

    [Fact]
    public void TheFileKeepsTheId_AlongWithOtherFields()
    {
        var document = new Document { Title = "T", Content = "c" };
        document.Fields["host"] = "x";
        var id = DocumentId.Ensure(document);

        var parsed = new DocumentSerializer().Parse(new DocumentSerializer().Serialize(document), "T");
        Assert.Equal(id, DocumentId.Get(parsed));
    }
}

public class DocumentIdRepositoryTests
{
    [Fact]
    public async Task Save_GivesANewDocumentAnId_AndKeepsItOnLaterSaves()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var repo = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
        var document = new Document { Title = "S", Content = "c" };

        await repo.SaveAsync(document);
        var id = DocumentId.Get(document);
        await repo.SaveAsync(document);
        var loaded = await repo.LoadAsync(document.RelativePath!);

        Assert.NotNull(id);
        Assert.Equal(id, DocumentId.Get(loaded!));
    }

    [Fact]
    public async Task Move_KeepsTheId()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var repo = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
        var document = new Document { Title = "S", Content = "c" };
        await repo.SaveAsync(document);
        var id = DocumentId.Get(document);

        await repo.MoveAsync(document, "Druga");

        Assert.Equal(id, DocumentId.Get((await repo.LoadAsync(document.RelativePath!))!));
    }
}

public class DocumentIdCopyDetectionTests
{
    [Fact]
    public async Task IsIdUsedByAnother_FileCopiedOutsideTheApp_IsDetected_AndRenewFixesIt()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var repo = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
        var index = new DocumentIndex(repo);
        var original = new Document { Title = "Original", Content = "c" };
        await repo.SaveAsync(original);

        // The file is copied in Explorer: the copy has the same _id.
        var folder = Path.Combine(temp.Path, TestFolders.FolderName);
        File.Copy(Path.Combine(folder, original.FileName!), Path.Combine(folder, "kopija.md"));
        await index.ReloadAsync();

        var copy = (await repo.LoadAsync("kopija.md"))!;
        var untouched = (await repo.LoadAsync(original.RelativePath!))!;

        Assert.True(index.IsIdUsedByAnother(copy));
        Assert.True(index.IsIdUsedByAnother(untouched)); // either of the two is "another" for the other

        DocumentId.Renew(copy);
        await repo.SaveAsync(copy);
        await index.ReloadAsync();

        Assert.False(index.IsIdUsedByAnother((await repo.LoadAsync("kopija.md"))!));
        Assert.False(index.IsIdUsedByAnother((await repo.LoadAsync(original.RelativePath!))!));
    }

    [Fact]
    public async Task IsIdUsedByAnother_SingleDocument_IsFalse()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var repo = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
        var index = new DocumentIndex(repo);
        var document = new Document { Title = "Jedna" };
        await repo.SaveAsync(document);
        await index.ReloadAsync();

        Assert.False(index.IsIdUsedByAnother(document));
    }
}
