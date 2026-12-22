using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class WorkspaceMarkerTests
{
    private static string MarkerPath(TempDirectory dir) => Path.Combine(dir.Path, ".sniplake-workspace.json");

    [Fact]
    public async Task Write_CreatesFileWithIdAndName_ReadReturnsThem()
    {
        using var temp = new TempDirectory();

        Assert.True(await WorkspaceMarker.WriteAsync(temp.Path, "abc", "Work", replace: true));

        Assert.Equal(new WorkspaceMarkerData("abc", "Work"), await WorkspaceMarker.ReadAsync(temp.Path));
        Assert.Contains("\"version\": 1", await File.ReadAllTextAsync(MarkerPath(temp)));
    }

    [Fact]
    public async Task Write_WithoutReplace_FillsOnlyMissingFields()
    {
        using var temp = new TempDirectory();
        await File.WriteAllTextAsync(MarkerPath(temp), "{\"version\":1,\"id\":\"keep\"}");

        await WorkspaceMarker.WriteAsync(temp.Path, "other", "Work", replace: false);

        Assert.Equal(new WorkspaceMarkerData("keep", "Work"), await WorkspaceMarker.ReadAsync(temp.Path));
    }

    [Fact]
    public async Task Write_WithReplace_OverwritesAndKeepsUnknownFields()
    {
        using var temp = new TempDirectory();
        await File.WriteAllTextAsync(MarkerPath(temp), "{\"version\":1,\"id\":\"old\",\"future\":{\"a\":1}}");

        await WorkspaceMarker.WriteAsync(temp.Path, "new", "Work", replace: true);

        Assert.Equal("new", (await WorkspaceMarker.ReadAsync(temp.Path))!.Id);
        Assert.Contains("\"future\"", await File.ReadAllTextAsync(MarkerPath(temp)));
    }

    [Fact]
    public async Task Write_CorruptFile_IsLeftAlone()
    {
        using var temp = new TempDirectory();
        await File.WriteAllTextAsync(MarkerPath(temp), "not json");

        Assert.False(await WorkspaceMarker.WriteAsync(temp.Path, "a", "b", replace: true));

        Assert.Equal("not json", await File.ReadAllTextAsync(MarkerPath(temp)));
        Assert.Null(await WorkspaceMarker.ReadAsync(temp.Path));
    }

    [Fact]
    public async Task Write_MissingFileAndNoCreate_DoesNothing()
    {
        using var temp = new TempDirectory();

        Assert.False(await WorkspaceMarker.WriteAsync(temp.Path, "a", "b", replace: true, createIfMissing: false));

        Assert.False(File.Exists(MarkerPath(temp)));
    }
}
