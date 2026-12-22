using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public sealed class ProjectInfoChangesTests
{
    private static ProjectInfo Base() => new("Alpha", "About", Kinds: new()
    {
        ["note"] = new(),
        ["plan"] = new(),
    });

    [Fact]
    public void The_same_properties_do_not_differ()
    {
        Assert.False(ProjectInfoChanges.Differ(Base(), Base()));
    }

    [Fact]
    public void Name_description_and_the_two_switches_are_changes()
    {
        Assert.True(ProjectInfoChanges.Differ(Base(), Base() with { Name = "Beta" }));
        Assert.True(ProjectInfoChanges.Differ(Base(), Base() with { Description = "Other" }));
        Assert.True(ProjectInfoChanges.Differ(Base(), Base() with { History = false }));
        Assert.True(ProjectInfoChanges.Differ(Base(), Base() with { RecycleBin = false }));
    }

    [Fact]
    public void A_status_turned_off_is_a_change()
    {
        var edited = Base() with { Statuses = ProjectStatuses.ToSetting([DocumentStatus.Editing, DocumentStatus.Done]) };

        Assert.True(ProjectInfoChanges.Differ(Base(), edited));
    }

    [Fact]
    public void A_kind_turned_on_or_moved_is_a_change()
    {
        var withSummary = Base();
        withSummary.Kinds!["summary"] = new();
        Assert.True(ProjectInfoChanges.Differ(Base(), withSummary));

        var moved = Base() with { Kinds = ProjectKinds.Arrange(Base().Kinds, [DocumentKind.Plan, DocumentKind.Note]) };
        Assert.True(ProjectInfoChanges.Differ(Base(), moved));
    }

    [Fact]
    public void A_changed_description_icon_or_colour_of_a_kind_is_a_change()
    {
        foreach (var edit in new Func<ProjectKindSetting, ProjectKindSetting>[]
                 {
                     s => s with { Purpose = "Our plans" }, s => s with { Icon = "lightbulb" }, s => s with { Color = "#AA11BB" },
                 })
        {
            var edited = Base();
            edited.Kinds!["plan"] = edit(edited.Kinds["plan"]);
            Assert.True(ProjectInfoChanges.Differ(Base(), edited));
        }
    }
}
