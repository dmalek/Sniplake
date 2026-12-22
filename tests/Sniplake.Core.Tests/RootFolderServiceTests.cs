using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class RootFolderServiceTests
{
    private readonly RootFolderService _service = new();

    [Fact]
    public async Task EnsureStructure_CreatesSubfoldersAndDefaultTemplate()
    {
        using var temp = new TempDirectory();
        var root = Path.Combine(temp.Path, "MyRoot");

        await _service.EnsureStructureAsync(root);

        foreach (var name in new[] { "projects", "templates", "actions" })
        {
            Assert.True(Directory.Exists(Path.Combine(root, name)), name);
        }
        Assert.True(File.Exists(Path.Combine(root, "templates", "default.md")));
    }

    [Fact]
    public async Task EnsureStructure_CreatesWorkspaceMarkerAndKeepsExistingOne()
    {
        using var temp = new TempDirectory();
        var marker = Path.Combine(temp.Path, ".sniplake-workspace.json");

        await _service.EnsureStructureAsync(temp.Path);
        Assert.Contains("\"version\": 1", await File.ReadAllTextAsync(marker));

        await File.WriteAllTextAsync(marker, "{\"version\":1,\"x\":2}");
        await _service.EnsureStructureAsync(temp.Path);
        Assert.Equal("{\"version\":1,\"x\":2}", await File.ReadAllTextAsync(marker));
    }

    [Fact]
    public async Task EnsureStructure_DoesNotOverwriteExistingTemplate()
    {
        using var temp = new TempDirectory();
        await _service.EnsureStructureAsync(temp.Path);
        var templatePath = Path.Combine(temp.Path, "templates", "default.md");
        await File.WriteAllTextAsync(templatePath, "custom");

        await _service.EnsureStructureAsync(temp.Path);

        Assert.Equal("custom", await File.ReadAllTextAsync(templatePath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative\\path")]
    public async Task EnsureStructure_RejectsInvalidPath(string path)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.EnsureStructureAsync(path));
    }

    [Fact]
    public void Exists_ReflectsDirectory()
    {
        using var temp = new TempDirectory();
        Assert.True(_service.Exists(temp.Path));
        Assert.False(_service.Exists(Path.Combine(temp.Path, "missing")));
        Assert.False(_service.Exists(""));
    }
}
