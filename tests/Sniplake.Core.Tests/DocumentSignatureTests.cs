using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentSignatureTests
{
    private sealed class FixedAuthor(string name) : IDocumentAuthor
    {
        public string Name { get; set; } = name;
    }

    private static DocumentRepository Create(TempDirectory temp, IDocumentAuthor? author)
    {
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        return new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer(), author: author);
    }

    [Fact]
    public async Task A_new_document_gets_the_author_as_creator_and_last_editor()
    {
        using var temp = new TempDirectory();
        var document = new Document { Title = "Prvi" };

        await Create(temp, new FixedAuthor("Ana")).SaveAsync(document);

        Assert.Equal("Ana", document.CreatedBy);
        Assert.Equal("Ana", document.UpdatedBy);
    }

    [Fact]
    public async Task A_later_save_by_someone_else_changes_only_the_last_editor()
    {
        using var temp = new TempDirectory();
        var author = new FixedAuthor("Ana");
        var repo = Create(temp, author);
        var document = new Document { Title = "Prvi" };
        await repo.SaveAsync(document);

        author.Name = "claude-code";
        var loaded = await repo.LoadAsync(document.RelativePath!);
        await repo.SaveAsync(loaded!);

        var reloaded = await repo.LoadAsync(document.RelativePath!);
        Assert.Equal("Ana", reloaded!.CreatedBy);
        Assert.Equal("claude-code", reloaded.UpdatedBy);
    }

    [Fact]
    public async Task Without_a_name_nothing_is_written_and_an_old_last_editor_is_cleared()
    {
        using var temp = new TempDirectory();
        var author = new FixedAuthor("claude-code");
        var repo = Create(temp, author);
        var document = new Document { Title = "Prvi" };
        await repo.SaveAsync(document);

        author.Name = "";
        await repo.SaveAsync(document);

        var text = await File.ReadAllTextAsync(Path.Combine(temp.Path, TestFolders.FolderName, document.FileName!));
        Assert.Contains("_createdBy: claude-code", text);
        Assert.DoesNotContain("_updatedBy", text);
    }

    [Fact]
    public async Task An_old_document_without_a_creator_is_not_given_one_by_a_later_save()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        Directory.CreateDirectory(Path.Combine(temp.Path, TestFolders.FolderName));
        await File.WriteAllTextAsync(Path.Combine(temp.Path, TestFolders.FolderName, "old.md"), "---\n_title: Old\n_created: 2020-01-01T10:00:00\n---\n\ntext");
        var repo = Create(temp, new FixedAuthor("Ana"));

        var document = await repo.LoadAsync("old.md");
        await repo.SaveAsync(document!);

        var reloaded = await repo.LoadAsync("old.md");
        Assert.True(string.IsNullOrEmpty(reloaded!.CreatedBy));
        Assert.Equal("Ana", reloaded.UpdatedBy);
    }

    [Fact]
    public async Task Rename_signs_the_last_editor()
    {
        using var temp = new TempDirectory();
        var author = new FixedAuthor("Ana");
        var repo = Create(temp, author);
        var document = new Document { Title = "Prvi" };
        await repo.SaveAsync(document);

        author.Name = "Ivo";
        await repo.RenameAsync(document, "Drugi");

        Assert.Equal("Ana", document.CreatedBy);
        Assert.Equal("Ivo", document.UpdatedBy);
    }

    [Fact]
    public void The_serializer_round_trips_the_signature_and_keeps_it_out_of_the_fields()
    {
        var serializer = new DocumentSerializer();
        var document = new Document { Title = "T", CreatedBy = "Ana", UpdatedBy = "claude-code" };

        var parsed = serializer.Parse(serializer.Serialize(document), "T");

        Assert.Equal("Ana", parsed.CreatedBy);
        Assert.Equal("claude-code", parsed.UpdatedBy);
        Assert.Empty(parsed.Fields);
    }

    [Fact]
    public void A_name_is_cleaned_to_one_short_line()
    {
        Assert.Equal("ab", DocumentSignature.Clean("  a\r\nb\t "));
        Assert.Equal(DocumentSignature.MaxLength, DocumentSignature.Clean(new string('x', 500)).Length);
        Assert.Equal("", DocumentSignature.Clean("  "));
        Assert.Equal("", DocumentSignature.Clean(null));
    }

    [Fact]
    public void The_current_user_is_an_author_with_the_profile_name()
    {
        var user = new CurrentUser();
        IDocumentAuthor author = user;
        Assert.Equal("", author.Name);

        user.Apply(new UserProfile { Name = " Ana " });

        Assert.Equal("Ana", author.Name);
    }
}
