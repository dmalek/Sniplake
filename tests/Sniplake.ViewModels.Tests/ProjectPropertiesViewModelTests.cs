using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Tests;

public sealed class ProjectPropertiesViewModelTests
{
    private static ProjectInfo Existing() => new("Alpha", "About", Kinds: new()
    {
        ["note"] = new(),
        ["plan"] = new(),
    });

    [Fact]
    public void A_new_project_starts_with_the_usual_kinds_and_Editing_and_Done()
    {
        var viewModel = new ProjectPropertiesViewModel(new ProjectInfo(string.Empty), isNew: true);

        Assert.Equal(DocumentKinds.ForNewProject.Count, viewModel.VisibleKinds.Count);
        Assert.All(DocumentKinds.ForNewProject, kind => Assert.Contains(viewModel.VisibleKinds, row => row.Kind == kind));
        Assert.Equal([DocumentStatus.Editing, DocumentStatus.Done], viewModel.Statuses.Where(s => s.IsOn).Select(s => s.Status));
        Assert.False(viewModel.CanAccept); // no name yet
    }

    [Fact]
    public void An_existing_project_shows_its_own_kinds_statuses_and_switches()
    {
        var viewModel = new ProjectPropertiesViewModel(Existing() with { History = false }, isNew: false);

        Assert.Equal([DocumentKind.Note, DocumentKind.Plan], viewModel.VisibleKinds.Select(r => r.Kind));
        Assert.Equal("About", viewModel.Description);
        Assert.False(viewModel.History);
        Assert.True(viewModel.RecycleBin);
        Assert.True(viewModel.CanAccept);
    }

    [Fact]
    public void Editing_and_Done_cannot_be_switched_off()
    {
        var viewModel = new ProjectPropertiesViewModel(Existing(), isNew: false);

        Assert.All(viewModel.Statuses, s => Assert.Equal(!ProjectStatuses.IsRequired(s.Status), s.CanToggle));
    }

    [Fact]
    public void The_arrows_move_a_kind_among_the_kinds_the_project_uses()
    {
        var viewModel = new ProjectPropertiesViewModel(Existing(), isNew: false);
        var document = viewModel.VisibleKinds[0];
        var plan = viewModel.VisibleKinds[1];
        Assert.False(document.CanMoveUp);
        Assert.True(document.CanMoveDown);

        document.MoveDownCommand.Execute(null);

        Assert.Equal([DocumentKind.Plan, DocumentKind.Note], viewModel.VisibleKinds.Select(r => r.Kind));
        Assert.False(plan.CanMoveUp);
        Assert.True(plan.CanMoveDown);
        Assert.False(document.CanMoveDown);
        var order = ProjectKinds.InOrder(viewModel.Build());
        Assert.True(order.ToList().IndexOf(DocumentKind.Plan) < order.ToList().IndexOf(DocumentKind.Note));
    }

    [Fact]
    public void Choosing_kinds_turns_exactly_those_on_and_never_leaves_none()
    {
        var viewModel = new ProjectPropertiesViewModel(Existing(), isNew: false);

        viewModel.SetEnabledKinds([DocumentKind.Plan, DocumentKind.Summary]);
        Assert.Equal([DocumentKind.Plan, DocumentKind.Summary], viewModel.VisibleKinds.Select(r => r.Kind).Order());

        viewModel.SetEnabledKinds([]);
        Assert.Equal(2, viewModel.VisibleKinds.Count); // an empty choice changes nothing
    }

    [Fact]
    public void Build_gives_the_entered_properties_and_keeps_what_the_dialog_does_not_edit()
    {
        var initial = Existing();
        initial.Kinds!["note"] = initial.Kinds["note"] with { Label = "My notes", Purpose = "Ideas" };
        var viewModel = new ProjectPropertiesViewModel(initial, isNew: false)
        {
            Name = "  Beta ",
            Description = " New text ",
            RecycleBin = false,
        };
        viewModel.Statuses.Single(s => s.Status == DocumentStatus.Obsolete).IsOn = false;

        var built = viewModel.Build();

        Assert.Equal("Beta", built.Name);
        Assert.Equal("New text", built.Description);
        Assert.False(built.RecycleBinEnabled);
        Assert.DoesNotContain(DocumentStatus.Obsolete, ProjectStatuses.EnabledOf(built));
        Assert.Equal("My notes", built.Kinds!["note"].Label);
        Assert.Equal("Ideas", built.Kinds["note"].Purpose);
    }

    [Fact]
    public void An_empty_name_cannot_be_accepted()
    {
        var viewModel = new ProjectPropertiesViewModel(Existing(), isNew: false);

        viewModel.Name = "   ";

        Assert.False(viewModel.CanAccept);
    }
}
