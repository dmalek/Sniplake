using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public sealed class FolderInfoTests
{
    private sealed class Env : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Env()
        {
            var paths = new RootFolderPaths();
            paths.Set(_temp.Path);
            Paths = paths;
            Directory.CreateDirectory(Path.Combine(paths.Projects, "alpha", "ideas", "old"));
            Directory.CreateDirectory(Path.Combine(paths.Projects, "beta"));
            Projects = new ProjectInfoService(paths);
            Infos = new FolderInfoService(Projects);
            Folders = new DocumentFolderService(FolderPathResolver.ForProjects(paths), new FolderTemplateAssignments(paths), Infos);
        }

        public RootFolderPaths Paths { get; }

        public ProjectInfoService Projects { get; }

        public FolderInfoService Infos { get; }

        public DocumentFolderService Folders { get; }

        public string ProjectFile(string project) => Path.Combine(Paths.Projects, project, ProjectInfoFile.FileName);

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Saved_properties_are_read_back_cleaned_and_live_in_the_project_file_only()
    {
        using var env = new Env();

        await env.Infos.SetAsync("alpha/ideas", new FolderInfo(" opis ", "#2f7cf6"));

        var info = await env.Infos.GetAsync("alpha/ideas");
        Assert.Equal("opis", info.Description);
        Assert.Equal("#2F7CF6", info.Color);
        Assert.Contains("\"folders\"", File.ReadAllText(env.ProjectFile("alpha")));
        Assert.Empty(Directory.GetFiles(Path.Combine(env.Paths.Projects, "alpha", "ideas")));
    }

    [Fact]
    public async Task Defaults_and_invalid_values_are_not_stored_and_the_entry_goes_away()
    {
        using var env = new Env();
        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("x"));

        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("  ", FolderInfo.DefaultColor));
        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);
        Assert.DoesNotContain("\"folders\"", File.ReadAllText(env.ProjectFile("alpha")));

        await env.Infos.SetAsync("alpha/ideas", new FolderInfo(null, "red"));
        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);
    }

    [Fact]
    public async Task The_icon_is_stored_when_known_and_not_the_default()
    {
        using var env = new Env();

        await env.Infos.SetAsync("alpha/ideas", new FolderInfo(null, null, "Folder-Open"));
        Assert.Equal("folder-open", (await env.Infos.GetAsync("alpha/ideas")).Icon);

        await env.Infos.SetAsync("alpha/ideas", new FolderInfo(null, null, "nonsense"));
        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);

        await env.Infos.SetAsync("alpha/ideas", new FolderInfo(null, null, FolderInfo.DefaultIcon));
        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);
    }

    [Fact]
    public async Task Saving_the_project_properties_keeps_the_folders()
    {
        using var env = new Env();
        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("opis"));

        await env.Projects.SetAsync("alpha", new ProjectInfo("alpha", "Novi opis"));
        await env.Projects.SetFeaturesAsync("alpha", recycleBin: false, history: null);

        Assert.Equal("opis", (await env.Infos.GetAsync("alpha/ideas")).Description);
    }

    [Fact]
    public async Task A_project_has_no_folder_properties()
    {
        using var env = new Env();

        await Assert.ThrowsAsync<ArgumentException>(() => env.Infos.SetAsync("alpha", new FolderInfo("x")));
    }

    [Fact]
    public async Task GetAll_lists_only_folders_that_have_properties()
    {
        using var env = new Env();
        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("Ideje"));

        var all = await env.Infos.GetAllAsync(["alpha", "alpha/ideas", "alpha/ideas/old", "beta"]);

        Assert.Equal("Ideje", Assert.Single(all).Value.Description);
        Assert.Equal("alpha/ideas", Assert.Single(all).Key);
    }

    [Fact]
    public async Task Renaming_a_folder_moves_its_properties_and_those_below_it()
    {
        using var env = new Env();
        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("a"));
        await env.Infos.SetAsync("alpha/ideas/old", new FolderInfo("b"));

        await env.Folders.RenameAsync("alpha/ideas", "thoughts");

        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);
        Assert.Equal("a", (await env.Infos.GetAsync("alpha/thoughts")).Description);
        Assert.Equal("b", (await env.Infos.GetAsync("alpha/thoughts/old")).Description);
    }

    [Fact]
    public async Task Moving_a_folder_into_another_project_takes_its_properties_along()
    {
        using var env = new Env();
        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("a"));
        await env.Infos.SetAsync("alpha/ideas/old", new FolderInfo("b"));

        await env.Folders.MoveAsync("alpha/ideas", "beta");

        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);
        Assert.Equal("a", (await env.Infos.GetAsync("beta/ideas")).Description);
        Assert.Equal("b", (await env.Infos.GetAsync("beta/ideas/old")).Description);
        Assert.DoesNotContain("\"folders\"", File.ReadAllText(env.ProjectFile("alpha")));
    }

    [Fact]
    public async Task Deleting_a_folder_drops_its_properties()
    {
        using var env = new Env();
        await env.Infos.SetAsync("alpha/ideas", new FolderInfo("a"));
        await env.Infos.SetAsync("alpha/ideas/old", new FolderInfo("b"));

        await env.Folders.DeleteAsync("alpha/ideas", deleteContents: true);
        Directory.CreateDirectory(Path.Combine(env.Paths.Projects, "alpha", "ideas", "old"));

        Assert.True((await env.Infos.GetAsync("alpha/ideas")).IsEmpty);
        Assert.True((await env.Infos.GetAsync("alpha/ideas/old")).IsEmpty);
    }
}
