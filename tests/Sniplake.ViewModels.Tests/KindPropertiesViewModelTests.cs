using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Tests;

public sealed class KindPropertiesViewModelTests
{
    private static ProjectInfo Info() => new("Alpha", Kinds: new()
    {
        ["note"] = new(Purpose: "Own words", Icon: "star", Color: "#112233"),
    });

    [Fact]
    public void It_starts_with_what_the_project_has_for_the_kind()
    {
        var viewModel = new KindPropertiesViewModel(DocumentKind.Note, Info(), "Notes");

        Assert.Equal("Notes", viewModel.Name);
        Assert.Equal("Own words", viewModel.Purpose);
        Assert.Equal("star", viewModel.Icon);
        Assert.Equal("#112233", viewModel.Color);
        Assert.Equal(["star"], viewModel.Icons.Where(i => i.IsSelected).Select(i => i.Key));
    }

    [Fact]
    public void A_kind_without_its_own_values_shows_the_defaults_and_an_empty_description()
    {
        var viewModel = new KindPropertiesViewModel(DocumentKind.Plan, Info(), "Plans");
        var defaults = DocumentKinds.Of(DocumentKind.Plan);

        Assert.Equal(string.Empty, viewModel.Purpose);
        Assert.Equal(defaults.Icon, viewModel.Icon);
        Assert.Equal(defaults.Color, viewModel.Color);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.PurposePlaceholder));
    }

    [Fact]
    public void Choosing_a_swatch_sets_the_colour()
    {
        var viewModel = new KindPropertiesViewModel(DocumentKind.Note, Info(), "Notes");
        var swatch = viewModel.Swatches[3];

        viewModel.SelectColorCommand.Execute(swatch);

        Assert.Equal(swatch.Hex, viewModel.Color);
        Assert.Equal([swatch.Hex], viewModel.Swatches.Where(s => s.IsSelected).Select(s => s.Hex));
    }

    [Fact]
    public void Restore_defaults_clears_the_description_and_puts_back_the_icon_and_colour_of_the_kind()
    {
        var viewModel = new KindPropertiesViewModel(DocumentKind.Note, Info(), "Notes");
        var defaults = DocumentKinds.Of(DocumentKind.Note);
        viewModel.SelectColorCommand.Execute(viewModel.Swatches[0]);

        viewModel.ResetCommand.Execute(null);

        Assert.Equal(string.Empty, viewModel.Purpose);
        Assert.Equal(defaults.Icon, viewModel.Icon);
        Assert.Equal(defaults.Color, viewModel.Color);
    }

    [Fact]
    public void Build_gives_what_was_chosen()
    {
        var viewModel = new KindPropertiesViewModel(DocumentKind.Note, Info(), "Notes");
        viewModel.Purpose = "Changed";
        viewModel.SelectIconCommand.Execute(viewModel.Icons.Single(i => i.Key == "book"));

        var edit = viewModel.Build();

        Assert.Equal(new KindAppearanceEdit("Changed", "book", "#112233"), edit);
    }
}
