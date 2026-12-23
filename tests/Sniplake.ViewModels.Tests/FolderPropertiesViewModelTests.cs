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
        Assert.True(viewModel.CanAccept);
    }

    [Fact]
    public void Shows_what_the_folder_has_and_builds_it_back()
    {
        var viewModel = new FolderPropertiesViewModel("ideas", new FolderInfo("opis", "#2F7CF6"));

        Assert.Equal(new FolderInfo("opis", "#2F7CF6"), viewModel.Build());
    }

    [Fact]
    public void A_bad_colour_blocks_accept_and_reset_restores_the_colour_but_keeps_the_description()
    {
        var viewModel = new FolderPropertiesViewModel("ideas", new FolderInfo("opis", "#2F7CF6"));

        viewModel.HexText = "zzz";
        Assert.False(viewModel.CanAccept);

        viewModel.ResetCommand.Execute(null);
        Assert.True(viewModel.CanAccept);
        Assert.Equal(new FolderInfo("opis", FolderInfo.DefaultColor).Cleaned(), viewModel.Build().Cleaned());
    }
}
