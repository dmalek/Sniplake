using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Tests;

public sealed class FolderPropertiesViewModelTests
{
    [Fact]
    public void Starts_with_the_default_colour()
    {
        var viewModel = new FolderPropertiesViewModel("ideas", new FolderInfo());

        Assert.Equal(FolderInfo.DefaultColor, viewModel.Color);
    }

    [Fact]
    public void Shows_what_the_folder_has_and_builds_it_back()
    {
        var viewModel = new FolderPropertiesViewModel("ideas", new FolderInfo("opis", "#2F7CF6"));

        Assert.Equal(new FolderInfo("opis", "#2F7CF6"), viewModel.Build());
    }

    [Fact]
    public void The_icon_is_chosen_built_and_reset()
    {
        var viewModel = new FolderPropertiesViewModel("ideas", new FolderInfo("opis", null, "folder-open"));
        Assert.Equal("folder-open", viewModel.Icon);
        Assert.Single(viewModel.Icons, i => i.IsSelected);

        viewModel.SelectIconCommand.Execute(viewModel.Icons.First(i => i.Key == "folder-zip"));
        Assert.Equal("folder-zip", viewModel.Build().Icon);

        viewModel.ResetCommand.Execute(null);
        Assert.Equal(FolderInfo.DefaultIcon, viewModel.Icon);
        Assert.Null(viewModel.Build().Icon);
    }

    [Fact]
    public void Reset_restores_the_colour_but_keeps_the_description()
    {
        var viewModel = new FolderPropertiesViewModel("ideas", new FolderInfo("opis", "#2F7CF6"));

        viewModel.SelectColorCommand.Execute(viewModel.Swatches[0]);

        viewModel.ResetCommand.Execute(null);
        Assert.Equal(new FolderInfo("opis", FolderInfo.DefaultColor).Cleaned(), viewModel.Build().Cleaned());
    }
}
