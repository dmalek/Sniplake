using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class WorkspaceLocationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sniplake-wl-" + Guid.NewGuid().ToString("N"));

    public WorkspaceLocationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void CombineForNew_PutsFolderNamedAfterWorkspaceInsideParent()
    {
        Assert.Equal(Path.Combine(_dir, "Work"), WorkspaceLocation.CombineForNew(_dir, " Work "));
    }

    [Fact]
    public void CombineForNew_ReplacesInvalidCharacters()
    {
        Assert.Equal(Path.Combine(_dir, "a_b"), WorkspaceLocation.CombineForNew(_dir, "a:b"));
    }

    [Theory]
    [InlineData("", "Work")]
    [InlineData("relative", "Work")]
    [InlineData("C:\\x", "")]
    [InlineData("C:\\x", "...")]
    public void CombineForNew_UnusableInput_ReturnsEmpty(string parent, string name)
    {
        Assert.Equal(string.Empty, WorkspaceLocation.CombineForNew(parent, name));
    }

    [Fact]
    public void Inspect_Missing()
    {
        Assert.Equal(FolderState.Missing, WorkspaceLocation.Inspect(Path.Combine(_dir, "none")));
    }

    [Fact]
    public void Inspect_Empty()
    {
        Assert.Equal(FolderState.Empty, WorkspaceLocation.Inspect(_dir));
    }

    [Fact]
    public void Inspect_WithStructure_IsWorkspace()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "templates"));
        Directory.CreateDirectory(Path.Combine(_dir, "projects"));
        File.WriteAllText(Path.Combine(_dir, "other.txt"), "x");

        Assert.Equal(FolderState.Workspace, WorkspaceLocation.Inspect(_dir));
    }

    [Fact]
    public void Inspect_WithMarkerFile_IsWorkspace()
    {
        File.WriteAllText(Path.Combine(_dir, ".sniplake-workspace.json"), "{}");

        Assert.Equal(FolderState.Workspace, WorkspaceLocation.Inspect(_dir));
    }

    [Fact]
    public void Inspect_OtherContent_IsNotEmpty()
    {
        File.WriteAllText(Path.Combine(_dir, "other.txt"), "x");

        Assert.Equal(FolderState.NotEmpty, WorkspaceLocation.Inspect(_dir));
    }

    [Fact]
    public void IsInsideWorkspace_ListedWorkspaceAndItsSubfolders()
    {
        var root = Path.Combine(_dir, "Work");
        var settings = new AppSettings { Workspaces = [new Workspace("Work", root)] };

        Assert.True(WorkspaceLocation.IsInsideWorkspace(settings, root));
        Assert.True(WorkspaceLocation.IsInsideWorkspace(settings, Path.Combine(root, "templates", "x")));
        Assert.False(WorkspaceLocation.IsInsideWorkspace(settings, Path.Combine(_dir, "Work2")));
        Assert.False(WorkspaceLocation.IsInsideWorkspace(settings, _dir));
    }

    [Fact]
    public void IsInsideWorkspace_UnlistedFolderWithStructure()
    {
        var root = Path.Combine(_dir, "Other");
        Directory.CreateDirectory(Path.Combine(root, "projects", "sub"));
        Directory.CreateDirectory(Path.Combine(root, "templates"));

        Assert.True(WorkspaceLocation.IsInsideWorkspace(new AppSettings(), root));
        Assert.True(WorkspaceLocation.IsInsideWorkspace(new AppSettings(), Path.Combine(root, "projects", "sub")));
    }

    [Fact]
    public void SuggestName_MakesNameUnique()
    {
        var settings = new AppSettings { Workspaces = [new Workspace("Work", @"C:\A")] };

        Assert.Equal("Work 2", WorkspaceLocation.SuggestName(settings, @"D:\x\Work"));
        Assert.Equal("Other", WorkspaceLocation.SuggestName(settings, @"D:\x\Other\"));
    }
}
