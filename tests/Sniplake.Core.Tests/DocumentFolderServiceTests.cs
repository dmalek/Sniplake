using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentFolderServiceTests
{
    private static DocumentFolderService Create(TempDirectory temp)
    {
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        Directory.CreateDirectory(TestFolders.DocumentsPath(paths));
        return new DocumentFolderService(TestFolders.Documents(paths), new FolderTemplateAssignments(paths));
    }

    private static string Documents(TempDirectory temp, string relative = "") =>
        Path.Combine(temp.Path, TestFolders.FolderName, relative.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    public async Task Create_MakesNestedFoldersAndList_ReturnsThemSorted()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);

        await service.CreateAsync("SQL/MSSQL/Indeksi");
        await service.CreateAsync("C#");

        Assert.Equal(new[] { "C#", "SQL", "SQL/MSSQL", "SQL/MSSQL/Indeksi" }, await service.ListAsync());
    }

    [Fact]
    public async Task List_OmitsHiddenFolders()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("Projekt/Plans");
        Directory.CreateDirectory(Documents(temp, "Projekt/.history"));
        Directory.CreateDirectory(Documents(temp, "Projekt/.recycle-bin/inner"));

        Assert.Equal(new[] { "Projekt", "Projekt/Plans" }, await service.ListAsync());
    }

    [Fact]
    public async Task Create_ExistingFolder_Fails()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("SQL");

        await Assert.ThrowsAsync<IOException>(() => service.CreateAsync("sql"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a/../b")]
    [InlineData("bad:name")]
    [InlineData("a//b")]
    [InlineData("trailing.")]
    [InlineData("../outside")]
    [InlineData(".history")]
    [InlineData("SQL/.recycle-bin")]
    public async Task Create_InvalidPath_IsRejected(string path)
    {
        using var temp = new TempDirectory();

        await Assert.ThrowsAsync<ArgumentException>(() => Create(temp).CreateAsync(path));
    }

    [Fact]
    public async Task Rename_ChangesLastSegment_AndKeepsContents()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("SQL/Stari");
        await File.WriteAllTextAsync(Path.Combine(Documents(temp, "SQL/Stari"), "n.md"), "x");

        var newPath = await service.RenameAsync("SQL/Stari", "Novi");

        Assert.Equal("SQL/Novi", newPath);
        Assert.True(File.Exists(Path.Combine(Documents(temp, "SQL/Novi"), "n.md")));
        Assert.False(Directory.Exists(Documents(temp, "SQL/Stari")));
    }

    [Fact]
    public async Task Rename_OnlyCaseChange_Works()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("sql");

        var newPath = await service.RenameAsync("sql", "SQL");

        Assert.Equal("SQL", newPath);
        Assert.Equal(new[] { "SQL" }, await service.ListAsync()); // exact case on disk
    }

    [Fact]
    public async Task Rename_ToExistingName_Fails()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("A");
        await service.CreateAsync("B");

        await Assert.ThrowsAsync<IOException>(() => service.RenameAsync("A", "B"));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("..")]
    [InlineData("")]
    public async Task Rename_InvalidName_IsRejected(string newName)
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("A");

        await Assert.ThrowsAsync<ArgumentException>(() => service.RenameAsync("A", newName));
    }

    [Fact]
    public async Task Move_PutsFolderUnderNewParent_AndToTopLevel()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("Posao/Serveri");
        await service.CreateAsync("SQL");

        Assert.Equal("SQL/Serveri", await service.MoveAsync("Posao/Serveri", "SQL"));
        Assert.Equal("Serveri", await service.MoveAsync("SQL/Serveri", ""));
        Assert.Equal(new[] { "Posao", "Serveri", "SQL" }, await service.ListAsync());
    }

    [Fact]
    public async Task Move_IntoItselfOrDescendant_IsRejected()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("A/B");

        await Assert.ThrowsAsync<ArgumentException>(() => service.MoveAsync("A", "A"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.MoveAsync("A", "A/B"));
    }

    [Fact]
    public async Task Move_NameConflictOrMissingParent_Fails()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("A/X");
        await service.CreateAsync("B/X");

        await Assert.ThrowsAsync<IOException>(() => service.MoveAsync("A/X", "B"));
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => service.MoveAsync("A/X", "Nope"));
    }

    [Fact]
    public async Task Delete_NonEmptyFolder_RequiresDeleteContents()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("A/B");
        await File.WriteAllTextAsync(Path.Combine(Documents(temp, "A/B"), "n.md"), "x");

        await Assert.ThrowsAsync<IOException>(() => service.DeleteAsync("A"));
        Assert.True(Directory.Exists(Documents(temp, "A")));

        await service.DeleteAsync("A", deleteContents: true);
        Assert.False(Directory.Exists(Documents(temp, "A")));
    }

    [Fact]
    public async Task Delete_EmptyFolder_Works_AndTopLevelIsProtected()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("Empty");

        await service.DeleteAsync("Empty");

        Assert.Empty(await service.ListAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync("", deleteContents: true));
    }

    [Fact]
    public async Task Delete_ReadOnlyFolderAndFiles_Works()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);
        await service.CreateAsync("A/B");
        var file = Path.Combine(Documents(temp, "A/B"), "n.md");
        await File.WriteAllTextAsync(file, "x");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        File.SetAttributes(Documents(temp, "A"), FileAttributes.ReadOnly | FileAttributes.Directory);
        File.SetAttributes(Documents(temp, "A/B"), FileAttributes.ReadOnly | FileAttributes.Directory);

        await service.DeleteAsync("A", deleteContents: true);

        Assert.False(Directory.Exists(Documents(temp, "A")));
    }

    [Fact]
    public async Task TemplateAssignments_FollowRenameMoveAndDelete()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        Directory.CreateDirectory(TestFolders.DocumentsPath(paths));
        var assignments = new FolderTemplateAssignments(paths);
        var service = new DocumentFolderService(TestFolders.Documents(paths), assignments);

        await service.CreateAsync("P/SQL/Prod");
        await service.CreateAsync("P/Arhiva");
        await assignments.SetAsync("P/SQL", "sql.md");
        await assignments.SetAsync("P/SQL/Prod", "server.md");

        await service.RenameAsync("P/SQL", "Baze");
        Assert.Equal("sql.md", await assignments.GetAsync("P/Baze"));
        Assert.Equal("server.md", await assignments.GetAsync("P/Baze/Prod"));

        await service.MoveAsync("P/Baze", "P/Arhiva");
        Assert.Equal("server.md", await assignments.GetAsync("P/Arhiva/Baze/Prod"));
        Assert.Null(await assignments.GetAsync("P/Baze"));

        await service.DeleteAsync("P/Arhiva", deleteContents: true);
        Assert.Null(await assignments.GetAsync("P/Arhiva/Baze/Prod"));
    }

    [Fact]
    public async Task Operations_OnMissingFolder_Throw()
    {
        using var temp = new TempDirectory();
        var service = Create(temp);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => service.RenameAsync("Nope", "X"));
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => service.DeleteAsync("Nope"));
    }
}
