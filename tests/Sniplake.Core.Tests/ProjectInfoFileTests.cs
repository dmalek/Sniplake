using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectInfoFileTests
{
    private static (DocumentFolderService Service, FolderTemplateAssignments Assignments, RootFolderPaths Paths) Create(TempDirectory temp)
    {
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        Directory.CreateDirectory(paths.Projects);
        var assignments = new FolderTemplateAssignments(paths);
        return (new DocumentFolderService(FolderPathResolver.ForProjects(paths), assignments), assignments, paths);
    }

    [Fact]
    public async Task Create_FirstLevelFolder_WritesProjectFileWithFolderName()
    {
        using var temp = new TempDirectory();
        var (service, _, paths) = Create(temp);

        await service.CreateAsync("SMIVen");
        await service.CreateAsync("SMIVen/Analysis");

        var info = await ProjectInfoFile.ReadAsync(Path.Combine(paths.Projects, "SMIVen"));
        Assert.Equal(new ProjectInfo("SMIVen", ""), info);
        Assert.False(File.Exists(Path.Combine(paths.Projects, "SMIVen", "Analysis", ProjectInfoFile.FileName)));
    }

    [Fact]
    public async Task Read_ParsesNameAndDescription_AndMissingFileGivesNull()
    {
        using var temp = new TempDirectory();
        var (_, _, paths) = Create(temp);
        var folder = Path.Combine(paths.Projects, "P");
        Directory.CreateDirectory(folder);
        Assert.Null(await ProjectInfoFile.ReadAsync(folder));

        await File.WriteAllTextAsync(Path.Combine(folder, ProjectInfoFile.FileName),
            "{ \"name\": \"SMIVen\", \"description\": \"Analiza i planiranje novog sustava.\" }");

        Assert.Equal(new ProjectInfo("SMIVen", "Analiza i planiranje novog sustava."), await ProjectInfoFile.ReadAsync(folder));
    }

    [Fact]
    public async Task Rename_KeepsChosenName_ButFollowsAutomaticName()
    {
        using var temp = new TempDirectory();
        var (service, _, paths) = Create(temp);
        await service.CreateAsync("A");
        await service.CreateAsync("B");
        await ProjectInfoFile.WriteAsync(Path.Combine(paths.Projects, "B"), new ProjectInfo("Chosen", "d"));

        await service.RenameAsync("A", "A2");
        await service.RenameAsync("B", "B2");

        Assert.Equal("A2", (await ProjectInfoFile.ReadAsync(Path.Combine(paths.Projects, "A2")))!.Name);
        Assert.Equal(new ProjectInfo("Chosen", "d"), await ProjectInfoFile.ReadAsync(Path.Combine(paths.Projects, "B2")));
    }

    [Fact]
    public async Task Service_FallsBackToFolderName_AndSavesTrimmedProperties()
    {
        using var temp = new TempDirectory();
        var (_, _, paths) = Create(temp);
        Directory.CreateDirectory(Path.Combine(paths.Projects, "Legacy"));
        var service = new ProjectInfoService(paths);

        Assert.Equal(new ProjectInfo("Legacy", ""), await service.GetAsync("Legacy"));

        await service.SetAsync("Legacy", new ProjectInfo(" Legacy ", " Opis \n"));

        Assert.Equal(new ProjectInfo("Legacy", "Opis"), await service.GetAsync("Legacy"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetAsync("Legacy/Sub"));
    }

    [Fact]
    public async Task Delete_ProjectWithOnlyProjectFile_CountsAsEmpty()
    {
        using var temp = new TempDirectory();
        var (service, _, paths) = Create(temp);
        await service.CreateAsync("P");

        await service.DeleteAsync("P");

        Assert.False(Directory.Exists(Path.Combine(paths.Projects, "P")));
    }

    [Fact]
    public async Task Project_HasNoDefaultTemplate_ButItsFoldersInheritFromTheAreaRoot()
    {
        using var temp = new TempDirectory();
        var (_, assignments, _) = Create(temp);

        await Assert.ThrowsAsync<InvalidOperationException>(() => assignments.SetAsync("P", "sql.md"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => assignments.SetAsync("", "area.md"));
        await assignments.SetAsync("P/Sub", "sub.md");

        Assert.Null(await assignments.GetOwnAsync("P"));
        Assert.Null(await assignments.GetAsync("P"));
        Assert.Equal("sub.md", await assignments.GetAsync("P/Sub/Deep"));
    }
}
