using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class HiddenPathsTests
{
    [Theory]
    [InlineData(".history", true)]
    [InlineData("Projekt/.history/a.md", true)]
    [InlineData("Projekt\\.recycle-bin\\a.md", true)]
    [InlineData(".sniplake-project.json", true)]
    [InlineData("Projekt/Plans/a.md", false)]
    [InlineData("a.b/c.md", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsHidden_LooksAtEverySegment(string? path, bool expected) =>
        Assert.Equal(expected, HiddenPaths.IsHidden(path));

    [Fact]
    public async Task LoadAll_SkipsDocumentsInHiddenFolders()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var visible = Path.Combine(TestFolders.DocumentsPath(paths), "Projekt", "Plans");
        var history = Path.Combine(TestFolders.DocumentsPath(paths), "Projekt", ".history");
        var bin = Path.Combine(TestFolders.DocumentsPath(paths), "Projekt", ".recycle-bin");
        Directory.CreateDirectory(visible);
        Directory.CreateDirectory(history);
        Directory.CreateDirectory(bin);
        const string text = "---\n_id: 3f2a\n---\nbody\n";
        await File.WriteAllTextAsync(Path.Combine(visible, "a.md"), text);
        await File.WriteAllTextAsync(Path.Combine(history, "b.md"), text);
        await File.WriteAllTextAsync(Path.Combine(bin, "c.md"), text);

        var repository = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
        var result = await repository.LoadAllAsync();

        Assert.Equal("Projekt/Plans/a.md", Assert.Single(result.Documents).RelativePath);
        Assert.Empty(result.Errors);
    }
}
