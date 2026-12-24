using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Onboarding;

namespace Sniplake.ViewModels.Tests;

public sealed class OnboardingTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-onb-" + Guid.NewGuid().ToString("N"));
    private readonly string _language = Loc.Language;

    public OnboardingTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        Loc.Initialize(_language);
        TempFolder.Delete(_temp);
    }

    private SettingsService Settings() => new(Path.Combine(_temp, "config", "settings.json"));

    private static WorkspaceLoader Loader(ISettingsService settings, string folder, bool sample) =>
        new(settings, new RootFolderService(), folder) { CreateSampleProject = sample };

    [Fact]
    public async Task First_run_with_the_sample_creates_a_project_with_documents_of_several_kinds_and_statuses()
    {
        Loc.Initialize("en");
        var result = await Loader(Settings(), Path.Combine(_temp, "ws"), sample: true).LoadAsync();

        var session = result.Session!;
        var projects = new ProjectCatalog(session.Paths).List();
        var project = Assert.Single(projects);
        Assert.Equal(Sniplake.Core.Onboarding.SampleProjectContent.Load("en").Name, project.Name);

        var documents = (await session.ProjectDocuments.LoadAllAsync()).Documents;
        Assert.Equal(6, documents.Count);
        var handedOff = Assert.Single(documents, d => DocumentStatusField.Get(d) == DocumentStatus.Out);
        Assert.Equal("Ana", DocumentStatusField.GetOutTo(handedOff));
        Assert.True(DocumentStatusField.GetExpectReturn(handedOff));
        Assert.Contains(documents, d => DocumentStatusField.Get(d) == DocumentStatus.Editing);
        Assert.Contains(documents, d => DocumentStatusField.Get(d) == DocumentStatus.Done);
        Assert.True((await session.ProjectInfos.GetAsync(project.Name)).Kinds!.Count >= 4);
    }

    [Fact]
    public async Task First_run_without_the_sample_creates_no_project()
    {
        var result = await Loader(Settings(), Path.Combine(_temp, "ws"), sample: false).LoadAsync();

        Assert.Empty(new ProjectCatalog(result.Session!.Paths).List());
    }

    [Fact]
    public async Task The_sample_is_made_once_and_not_for_a_workspace_loaded_later()
    {
        var settings = Settings();
        var loader = Loader(settings, Path.Combine(_temp, "ws"), sample: true);
        await loader.LoadAsync();
        Assert.False(loader.CreateSampleProject);

        var other = Path.Combine(_temp, "other");
        var stored = await settings.LoadAsync();
        stored.Workspaces.Add(new Workspace("Other", other));
        WorkspaceCatalog.Activate(stored, "Other");
        Directory.CreateDirectory(other);
        await settings.SaveAsync(stored);

        var second = await loader.LoadAsync();

        Assert.Empty(new ProjectCatalog(second.Session!.Paths).List());
    }

    [Fact]
    public async Task An_existing_project_is_never_joined_by_the_sample()
    {
        var folder = Path.Combine(_temp, "ws");
        Directory.CreateDirectory(Path.Combine(folder, "projects", "Mine"));

        var result = await Loader(Settings(), folder, sample: true).LoadAsync();

        var project = Assert.Single(new ProjectCatalog(result.Session!.Paths).List());
        Assert.Equal("Mine", project.Name);
    }

    [Fact]
    public void The_example_has_the_same_documents_in_both_languages_and_a_complete_header_in_each()
    {
        var english = Sniplake.Core.Onboarding.SampleProjectContent.Load("en");
        var croatian = Sniplake.Core.Onboarding.SampleProjectContent.Load("hr");

        Assert.NotEqual(english.Name, croatian.Name);
        Assert.Equal(6, english.Documents.Count);
        Assert.NotNull(Assert.Single(english.Documents, d => d.Status == DocumentStatus.Out).HandOff);
        Assert.Equal(english.Documents.Select(d => (d.Kind, d.Status)), croatian.Documents.Select(d => (d.Kind, d.Status)));
        Assert.All(english.Documents.Concat(croatian.Documents), d => Assert.False(string.IsNullOrWhiteSpace(d.Body)));
    }

    private static WelcomeViewModel Model(AppSettings settings) =>
        new(settings, "sniplake-mcp", "C:/ws", new Sniplake.ViewModels.Dialogs.NoDialogs());

    [Fact]
    public async Task Finishing_writes_the_choices_into_the_settings()
    {
        var settings = new AppSettings();
        var model = Model(settings);
        model.SelectedTheme = model.Themes.First(t => t.Value == AppTheme.Dark);
        model.SelectedOpenMode = model.OpenModes.First(m => m.Value == DocumentOpenMode.Preview);
        model.SelectedLanguage = model.Languages.First(l => l.Value == "hr");
        model.Name = "  Ana ";

        Assert.False(await model.NextAsync());
        Assert.False(await model.NextAsync());
        Assert.False(await model.NextAsync());
        Assert.True(await model.NextAsync());
        model.Apply(settings);

        Assert.Equal(AppTheme.Dark, settings.Theme);
        Assert.Equal(DocumentOpenMode.Preview, settings.DocumentOpenMode);
        Assert.Equal("hr", settings.Language);
        Assert.Equal("Ana", settings.Profile.Name);
        Assert.NotEqual(Guid.Empty, settings.Profile.Id);
    }

    [Fact]
    public void Skipping_keeps_only_language_and_theme()
    {
        var settings = new AppSettings();
        var model = Model(settings);
        model.SelectedTheme = model.Themes.First(t => t.Value == AppTheme.Light);
        model.SelectedOpenMode = model.OpenModes.First(m => m.Value == DocumentOpenMode.Edit);
        model.Name = "Ana";

        model.Apply(settings);

        Assert.Equal(AppTheme.Light, settings.Theme);
        Assert.Equal(DocumentOpenMode.BlockEdit, settings.DocumentOpenMode);
        Assert.Equal(string.Empty, settings.Profile.Name);
    }

    [Fact]
    public void The_connection_text_follows_the_chosen_tool()
    {
        var model = new WelcomeViewModel(new AppSettings(), "C:/app/mcp/sniplake-mcp.exe", "C:/ws", new Sniplake.ViewModels.Dialogs.NoDialogs());
        Assert.Contains("mcpServers", model.ConfigText);

        model.SelectedClient = model.Clients.First(c => c.Value == McpClient.VsCode);

        Assert.Contains("\"servers\"", model.ConfigText);
        Assert.Contains("sniplake-mcp.exe", model.ConfigText);
    }

    [Fact]
    public async Task A_workspace_of_their_own_is_created_activated_and_gets_no_default_folder()
    {
        var settings = new AppSettings();
        var model = Model(settings);
        model.IsWorkspaceDefault = false;
        model.IsWorkspaceNew = true;
        model.NewWorkspace.Name = "Mine";
        model.NewWorkspace.Path = _temp;

        for (var i = 0; i < WelcomeViewModel.StepCount - 1; i++)
        {
            Assert.False(await model.NextAsync());
        }

        Assert.True(await model.NextAsync());
        model.Apply(settings);

        var workspace = Assert.Single(settings.Workspaces);
        Assert.Equal("Mine", workspace.Name);
        Assert.Equal(Path.Combine(_temp, "Mine"), workspace.Path);
        Assert.Equal("Mine", settings.ActiveWorkspace);
        Assert.True(Directory.Exists(Path.Combine(workspace.Path, "projects")));
        Assert.True(model.WantsSampleProject);
    }

    [Fact]
    public async Task A_name_that_is_not_valid_keeps_the_dialog_on_the_workspace_step()
    {
        var model = Model(new AppSettings());
        Assert.False(await model.NextAsync()); // to the workspace step
        model.IsWorkspaceDefault = false;
        model.IsWorkspaceNew = true;
        model.NewWorkspace.Name = "  ";

        Assert.False(await model.NextAsync());

        Assert.Equal(1, model.Step);
        Assert.True(model.NewWorkspace.HasError);
    }

    [Fact]
    public async Task An_existing_workspace_is_connected_and_gets_no_sample()
    {
        var existing = Path.Combine(_temp, "old");
        await new RootFolderService().EnsureStructureAsync(existing);
        var settings = new AppSettings();
        var model = Model(settings);
        model.IsWorkspaceDefault = false;
        model.IsWorkspaceExisting = true;
        model.ExistingWorkspace.Path = existing;
        model.ExistingWorkspace.Name = "Old";

        for (var i = 0; i < WelcomeViewModel.StepCount; i++)
        {
            await model.NextAsync();
        }

        model.Apply(settings);

        Assert.True(model.Finished);
        Assert.Equal(existing, Assert.Single(settings.Workspaces).Path);
        Assert.False(model.WantsSampleProject);
    }
}
