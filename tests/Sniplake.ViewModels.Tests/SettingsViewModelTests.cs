using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Settings;

namespace Sniplake.ViewModels.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    private async Task<(SettingsViewModel Settings, SettingsService Service, WorkspaceSession Session)> CreateAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var service = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(service, new RootFolderService(), root));
        await context.LoadAsync();
        var session = context.Current!;
        return (new SettingsViewModel(session), service, session);
    }

    [Fact]
    public async Task The_choices_start_from_the_current_settings_and_are_saved_without_losing_other_settings()
    {
        var (settings, service, session) = await CreateAsync();
        var before = await service.LoadAsync();
        before.ListViewMode = 2;
        await service.SaveAsync(before);

        settings.SelectedLanguage = settings.Languages.Single(language => language.Code == "hr");
        settings.SelectedTheme = settings.Themes.Single(theme => theme.Value == AppTheme.Dark);
        settings.McpTag = "  Assistant ";
        Assert.True(await settings.SaveAsync());

        var saved = await service.LoadAsync();
        Assert.Equal("hr", saved.Language);
        Assert.Equal(AppTheme.Dark, saved.Theme);
        Assert.Equal("Assistant", saved.McpDocumentTag);
        Assert.Equal(2, saved.ListViewMode); // what the window does not show is kept
        Assert.Equal(AppTheme.Dark, session.Settings.Theme);
    }

    [Fact]
    public async Task A_tag_with_a_comma_cannot_be_saved()
    {
        var (settings, service, _) = await CreateAsync();

        settings.McpTag = "a,b";

        Assert.True(settings.HasMcpTagWarning);
        Assert.False(settings.CanSave);
        Assert.False(await settings.SaveAsync());
        Assert.Equal("AI", (await service.LoadAsync()).McpDocumentTag);
    }

    [Fact]
    public async Task The_default_filter_and_editor_mode_are_saved_and_the_list_and_editor_use_them()
    {
        var (settings, service, session) = await CreateAsync();
        Assert.Equal(Sniplake.Core.Models.StatusFilters.NotObsolete, settings.SelectedFilter.Value);
        Assert.Equal(DocumentOpenMode.BlockEdit, settings.SelectedOpenMode.Value);

        settings.SelectedFilter = settings.Filters.Single(choice => choice.Value == Sniplake.Core.Models.StatusFilters.NotClosed);
        settings.SelectedOpenMode = settings.OpenModes.Single(choice => choice.Value == DocumentOpenMode.Preview);
        Assert.True(await settings.SaveAsync());

        var saved = await service.LoadAsync();
        Assert.Equal(Sniplake.Core.Models.StatusFilters.NotClosed, saved.DefaultStatusFilter);
        Assert.Equal(DocumentOpenMode.Preview, saved.DocumentOpenMode);
        Assert.Equal(DocumentOpenMode.Preview, session.Settings.DocumentOpenMode);
    }
}
