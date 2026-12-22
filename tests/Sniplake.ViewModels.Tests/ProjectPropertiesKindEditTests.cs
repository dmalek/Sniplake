using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Tests;

public sealed class ProjectPropertiesKindEditTests
{
    private static ProjectInfo Info() => new("Alpha", Kinds: new()
    {
        ["note"] = new(Label: "Mine"),
        ["plan"] = new(),
    });

    [Fact]
    public void A_kind_edit_shows_in_the_row_and_is_kept_in_the_built_project()
    {
        var viewModel = new ProjectPropertiesViewModel(Info(), isNew: false);
        var row = viewModel.VisibleKinds.Single(k => k.Kind == DocumentKind.Plan);

        viewModel.ApplyKindEdit(row, new KindAppearanceEdit("  Our plans  ", "star", "#112233"));

        Assert.Equal("Our plans", row.Purpose);
        Assert.Equal("star", row.Icon);
        Assert.Equal("#112233", row.Color);
        var plan = viewModel.Build().Kinds!["plan"];
        Assert.Equal(new ProjectKindSetting(Purpose: "Our plans", Icon: "star", Color: "#112233"), plan);
        Assert.Equal("Mine", viewModel.Build().Kinds!["note"].Label); // the other kinds keep what they had
    }

    [Fact]
    public void The_defaults_are_not_written_into_the_project_and_the_dialog_starts_from_the_earlier_edit()
    {
        var viewModel = new ProjectPropertiesViewModel(Info(), isNew: false);
        var row = viewModel.VisibleKinds.Single(k => k.Kind == DocumentKind.Plan);
        var defaults = DocumentKinds.Of(DocumentKind.Plan);

        viewModel.ApplyKindEdit(row, new KindAppearanceEdit(string.Empty, defaults.Icon, defaults.Color));
        Assert.Equal(new ProjectKindSetting(), viewModel.Build().Kinds!["plan"]);

        viewModel.ApplyKindEdit(row, new KindAppearanceEdit(null, "book", "#ABCDEF"));
        Assert.Equal("book", viewModel.CreateKindProperties(row).Build().Icon);
    }
}
