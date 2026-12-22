using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectKindsTests
{
    private sealed record Setup(
        ProjectKindService Kinds, ProjectInfoService Info, FolderTemplateAssignments Assignments,
        DocumentFolderService Folders, RootFolderPaths Paths);

    private static async Task<Setup> CreateAsync(TempDirectory temp)
    {
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        Directory.CreateDirectory(paths.Projects);
        var assignments = new FolderTemplateAssignments(paths);
        var info = new ProjectInfoService(paths);
        var folders = new DocumentFolderService(FolderPathResolver.ForProjects(paths), assignments);
        await folders.CreateAsync("P");
        return new Setup(new ProjectKindService(paths, info), info, assignments, folders, paths);
    }

    [Fact]
    public async Task Order_DefaultsToTheCatalogOrder_AndTheUserCanChangeIt()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        // The six kinds of software development; the order of the others follows them in the catalog.
        foreach (var kind in ProjectProfiles.Find("software")!.Kinds)
        {
            await s.Kinds.EnableAsync("P", kind);
        }

        Assert.Equal(
            [DocumentKind.Note, DocumentKind.Analysis, DocumentKind.Specification, DocumentKind.Plan, DocumentKind.Decision, DocumentKind.Summary],
            ProjectKinds.Enabled(await s.Info.GetAsync("P")));

        await s.Kinds.SetOrderAsync("P", [DocumentKind.Summary, DocumentKind.Note, DocumentKind.Plan]);

        var info = await s.Info.GetAsync("P");
        Assert.Equal(
            [DocumentKind.Summary, DocumentKind.Note, DocumentKind.Plan, DocumentKind.Analysis, DocumentKind.Specification, DocumentKind.Decision],
            ProjectKinds.Enabled(info));
    }

    [Fact]
    public async Task NewProject_HasNoKinds()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);

        Assert.Empty(ProjectKinds.Enabled(await s.Info.GetAsync("P")));
    }

    [Fact]
    public async Task Enable_RecordsKindAndCreatesTemplate_ButNoFolder()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);

        await s.Kinds.EnableAsync("P", DocumentKind.Plan);

        var info = await s.Info.GetAsync("P");
        Assert.True(ProjectKinds.IsEnabled(info, DocumentKind.Plan));
        Assert.False(Directory.Exists(Path.Combine(s.Paths.Projects, "P", "plans")));
        Assert.True(File.Exists(Path.Combine(s.Paths.Templates, "plan.md")));
    }

    [Fact]
    public async Task Enable_KeepsAnExistingTemplateOfTheSameName()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        Directory.CreateDirectory(s.Paths.Templates);
        await File.WriteAllTextAsync(Path.Combine(s.Paths.Templates, "plan.md"), "mine");

        await s.Kinds.EnableAsync("P", DocumentKind.Plan);

        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(s.Paths.Templates, "plan.md")));
    }

    [Fact]
    public async Task Disable_RemovesTheKindFromTheList_AndTouchesNoFolderOrDocument()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Folders.CreateAsync("P/summaries");
        await File.WriteAllTextAsync(Path.Combine(s.Paths.Projects, "P", "summaries", "a.md"), "x");
        await s.Kinds.EnableAsync("P", DocumentKind.Summary);

        await s.Kinds.DisableAsync("P", DocumentKind.Summary);

        var info = await s.Info.GetAsync("P");
        Assert.True(File.Exists(Path.Combine(s.Paths.Projects, "P", "summaries", "a.md")));
        Assert.Empty(ProjectKinds.Enabled(info));
        Assert.Null(ProjectKinds.SettingOf(info, DocumentKind.Summary)); // only kinds that are on are in the list
    }

    [Fact]
    public async Task AFolderCalledLikeAKind_IsAnOrdinaryFolder()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Kinds.EnableAsync("P", DocumentKind.Plan);
        await s.Folders.CreateAsync("P/plans");
        await s.Folders.CreateAsync("P/Other");

        Assert.Equal("P/Roadmaps", await s.Folders.RenameAsync("P/plans", "Roadmaps"));
        Assert.Equal("P/Other/Roadmaps", await s.Folders.MoveAsync("P/Roadmaps", "P/Other"));
    }

    [Fact]
    public async Task SetAppearance_KeepsOnlyWhatDiffersFromTheDefaults()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Kinds.EnableAsync("P", DocumentKind.Plan);

        await s.Kinds.SetAppearanceAsync("P", DocumentKind.Plan, "  Our roadmap ", "Lightbulb", "#aa11bb");
        var changed = ProjectKinds.SettingOf(await s.Info.GetAsync("P"), DocumentKind.Plan)!;
        Assert.Equal(("Our roadmap", "lightbulb", "#AA11BB"), (changed.Purpose, changed.Icon, changed.Color));

        // The defaults, nothing and invalid values are all stored as nothing.
        var defaults = DocumentKinds.Of(DocumentKind.Plan);
        await s.Kinds.SetAppearanceAsync("P", DocumentKind.Plan, " ", defaults.Icon, defaults.Color);
        var reset = ProjectKinds.SettingOf(await s.Info.GetAsync("P"), DocumentKind.Plan)!;
        Assert.Equal((null, null, null), (reset.Purpose, reset.Icon, reset.Color));

        await s.Kinds.SetAppearanceAsync("P", DocumentKind.Plan, null, "../evil", "red");
        var invalid = ProjectKinds.SettingOf(await s.Info.GetAsync("P"), DocumentKind.Plan)!;
        Assert.Equal((null, null), (invalid.Icon, invalid.Color));
    }

    [Fact]
    public async Task SetAppearance_OfAKindThatIsOff_IsRefused()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => s.Kinds.SetAppearanceAsync("P", DocumentKind.Plan, "x", null, null));
    }

    [Fact]
    public async Task EnsureStructure_DoesNotCreateKindTemplates()
    {
        using var temp = new TempDirectory();

        await new RootFolderService().EnsureStructureAsync(temp.Path);

        foreach (var kind in DocumentKinds.Templated)
        {
            Assert.False(File.Exists(Path.Combine(temp.Path, "templates", DocumentKinds.TemplateFileName(kind))));
        }
    }

    [Fact]
    public async Task EnsureTemplates_CreatesOnlyMissingTemplatesOfKindsInTheProject_AndKeepsExistingOnes()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Kinds.EnableAsync("P", DocumentKind.Plan);
        await s.Kinds.EnableAsync("P", DocumentKind.Analysis);
        var templates = Path.Combine(temp.Path, "templates");
        File.Delete(Path.Combine(templates, "analysis.md"));
        await File.WriteAllTextAsync(Path.Combine(templates, "plan.md"), "mine");

        await s.Kinds.EnsureTemplatesAsync("P");

        Assert.True(File.Exists(Path.Combine(templates, "analysis.md")));
        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(templates, "plan.md")));
        Assert.False(File.Exists(Path.Combine(templates, "risk.md"))); // that kind is not in the project
    }

    [Fact]
    public async Task Apply_TurnsKindsOnAndOff_SavesOrder_AndCreatesMissingTemplates()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Kinds.EnableAsync("P", DocumentKind.Plan);
        await s.Kinds.EnableAsync("P", DocumentKind.Risk);
        var templates = Path.Combine(temp.Path, "templates");
        File.Delete(Path.Combine(templates, "plan.md")); // missing although the kind stays in the project

        var desired = new ProjectInfo("P", Kinds: new Dictionary<string, ProjectKindSetting>
        {
            ["analysis"] = new(), // the position in the list is the order
            ["plan"] = new(),
        });
        await s.Kinds.ApplyAsync("P", desired);

        var info = await s.Info.GetAsync("P");
        Assert.Equal([DocumentKind.Analysis, DocumentKind.Plan], ProjectKinds.Enabled(info));
        Assert.True(File.Exists(Path.Combine(templates, "analysis.md")));
        Assert.True(File.Exists(Path.Combine(templates, "plan.md")));
        Assert.False(ProjectKinds.IsEnabled(info, DocumentKind.Risk));
    }

    [Fact]
    public async Task KindTemplates_CannotBeDeleted()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Kinds.EnableAsync("P", DocumentKind.Plan);
        var templates = new TemplateService(s.Paths, new DocumentSerializer(), s.Assignments);

        await Assert.ThrowsAsync<InvalidOperationException>(() => templates.DeleteTemplateAsync("plan.md"));
        Assert.True(File.Exists(Path.Combine(s.Paths.Templates, "plan.md")));
    }

    [Fact]
    public async Task SavingNameAndDescription_KeepsKindsAndUnknownFields()
    {
        using var temp = new TempDirectory();
        var s = await CreateAsync(temp);
        await s.Kinds.EnableAsync("P", DocumentKind.Plan);
        var file = Path.Combine(s.Paths.Projects, "P", ProjectInfoFile.FileName);
        var text = (await File.ReadAllTextAsync(file)).Replace("\"version\": 1", "\"version\": 1, \"future\": 7");
        File.SetAttributes(file, FileAttributes.Normal); // the file is hidden
        await File.WriteAllTextAsync(file, text);

        await s.Info.SetAsync("P", new ProjectInfo("P", "Opis"));

        var after = await File.ReadAllTextAsync(file);
        Assert.Contains("\"future\": 7", after);
        Assert.True(ProjectKinds.IsEnabled(await s.Info.GetAsync("P"), DocumentKind.Plan));
        Assert.Equal("Opis", (await s.Info.GetAsync("P")).Description);
    }
}
