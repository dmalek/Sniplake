using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class FolderTemplateAssignmentsTests
{
    private static (FolderTemplateAssignments Assignments, string FilePath, TempDirectory Temp) Create()
    {
        var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        return (new FolderTemplateAssignments(paths), Path.Combine(paths.Templates, ".folders.json"), temp);
    }

    [Fact]
    public async Task Set_WritesPlanFormat_AndGetFindsIt()
    {
        var (assignments, file, temp) = Create();
        using var _ = temp;

        await assignments.SetAsync("P/SQL", "sql-query.md");
        await assignments.SetAsync("P/Serveri", "server.md");

        var json = await File.ReadAllTextAsync(file);
        Assert.Contains("\"P/SQL\": \"sql-query.md\"", json);
        Assert.Contains("\"P/Serveri\": \"server.md\"", json);
        Assert.Equal("sql-query.md", await assignments.GetAsync("P/SQL"));
    }

    [Fact]
    public async Task Get_InheritsFromNearestParent()
    {
        var (assignments, _, temp) = Create();
        using var _ = temp;
        await assignments.SetAsync("P/Docs", "default.md");
        await assignments.SetAsync("P/Docs/SQL", "sql.md");

        Assert.Equal("sql.md", await assignments.GetAsync("P/Docs/SQL/MSSQL"));
        Assert.Equal("default.md", await assignments.GetAsync("P/Docs/C#/Async"));
        Assert.Null(await assignments.GetAsync("P/Other"));
    }

    [Fact]
    public async Task Get_IsCaseInsensitive()
    {
        var (assignments, _, temp) = Create();
        using var _ = temp;
        await assignments.SetAsync("P/SQL", "sql.md");

        Assert.Equal("sql.md", await assignments.GetAsync("P/sql/mssql"));
    }

    [Fact]
    public async Task Set_Null_RemovesAssignment()
    {
        var (assignments, _, temp) = Create();
        using var _ = temp;
        await assignments.SetAsync("P/SQL", "sql.md");

        await assignments.SetAsync("P/SQL", null);

        Assert.Null(await assignments.GetAsync("P/SQL"));
    }

    [Fact]
    public async Task Move_RekeysFolderAndSubfolders_ButNotSiblingsWithSamePrefix()
    {
        var (assignments, _, temp) = Create();
        using var _ = temp;
        await assignments.SetAsync("P/SQL", "a.md");
        await assignments.SetAsync("P/SQL/Prod", "b.md");
        await assignments.SetAsync("P/SQL2", "c.md");

        await assignments.MoveAsync("P/SQL", "P/Baze/Relacijske");

        Assert.Equal("a.md", await assignments.GetAsync("P/Baze/Relacijske"));
        Assert.Equal("b.md", await assignments.GetAsync("P/Baze/Relacijske/Prod"));
        Assert.Equal("c.md", await assignments.GetAsync("P/SQL2"));
        Assert.Null(await assignments.GetAsync("P/SQL"));
    }

    [Fact]
    public async Task Remove_DropsFolderAndSubfolders()
    {
        var (assignments, _, temp) = Create();
        using var _ = temp;
        await assignments.SetAsync("P/SQL", "a.md");
        await assignments.SetAsync("P/SQL/Prod", "b.md");
        await assignments.SetAsync("P/C#", "c.md");

        await assignments.RemoveAsync("P/SQL");

        Assert.Null(await assignments.GetAsync("P/SQL/Prod"));
        Assert.Equal("c.md", await assignments.GetAsync("P/C#"));
    }

    [Fact]
    public async Task CorruptFile_IsTreatedAsEmpty_AndReplacedOnNextChange()
    {
        var (assignments, file, temp) = Create();
        using var _ = temp;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "{ not json");

        Assert.Null(await assignments.GetAsync("P/SQL"));
        await assignments.SetAsync("P/SQL", "sql.md");

        Assert.Equal("sql.md", await assignments.GetAsync("P/SQL"));
    }
}
