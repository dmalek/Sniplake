using System.Text.Json;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>The icon, colour and purpose of a kind: the project's own choice when it is valid, else the default of the kind.</summary>
public class KindAppearanceTests
{
    private static ProjectInfo With(ProjectKindSetting setting) => new("P", Kinds: new() { ["plan"] = setting });

    [Fact]
    public void Every_kind_has_a_known_default_icon_and_a_valid_default_colour()
    {
        foreach (var definition in DocumentKinds.Definitions)
        {
            Assert.True(KindIcons.IsKnown(definition.Icon), $"{definition.Key}: {definition.Icon}");
            Assert.Equal(definition.Color, KindColors.Normalize(definition.Color));
        }
        Assert.Contains(KindIcons.Generic, KindIcons.All);
    }

    [Fact]
    public void Without_a_setting_the_defaults_are_used()
    {
        Assert.Equal(DocumentKinds.Of(DocumentKind.Plan).Icon, ProjectKinds.IconOf(null, DocumentKind.Plan));
        Assert.Equal(DocumentKinds.Of(DocumentKind.Plan).Color, ProjectKinds.ColorOf(new ProjectInfo("P"), DocumentKind.Plan));
        Assert.Equal(DocumentKinds.Purpose(DocumentKind.Plan), ProjectKinds.PurposeOf(With(new()), DocumentKind.Plan));
    }

    [Fact]
    public void The_projects_own_choices_are_used_when_valid()
    {
        var info = With(new(Icon: "Lightbulb", Color: " #aa11bb ", Purpose: "  Our roadmap  "));

        Assert.Equal("lightbulb", ProjectKinds.IconOf(info, DocumentKind.Plan));
        Assert.Equal("#AA11BB", ProjectKinds.ColorOf(info, DocumentKind.Plan));
        Assert.Equal("Our roadmap", ProjectKinds.PurposeOf(info, DocumentKind.Plan));
    }

    [Fact]
    public void Invalid_choices_fall_back_to_the_defaults()
    {
        var info = With(new(Icon: "../../evil", Color: "red; background:url(x)", Purpose: " \u0007\n "));

        Assert.Equal(DocumentKinds.Of(DocumentKind.Plan).Icon, ProjectKinds.IconOf(info, DocumentKind.Plan));
        Assert.Equal(DocumentKinds.Of(DocumentKind.Plan).Color, ProjectKinds.ColorOf(info, DocumentKind.Plan));
        Assert.Equal(DocumentKinds.Purpose(DocumentKind.Plan), ProjectKinds.PurposeOf(info, DocumentKind.Plan));
    }

    [Fact]
    public void The_own_purpose_is_null_without_one_so_the_ui_can_show_its_translated_description()
    {
        Assert.Null(ProjectKinds.OwnPurposeOf(null, DocumentKind.Plan));
        Assert.Null(ProjectKinds.OwnPurposeOf(With(new()), DocumentKind.Plan));
        Assert.Null(ProjectKinds.OwnPurposeOf(With(new(Purpose: " \n ")), DocumentKind.Plan));
        Assert.Equal("Our roadmap", ProjectKinds.OwnPurposeOf(With(new(Purpose: " Our roadmap ")), DocumentKind.Plan));
    }

    [Fact]
    public void A_purpose_is_cleaned_and_kept_short()
    {
        var info = With(new(Purpose: "line one\nline two" + new string('x', 400)));

        var purpose = ProjectKinds.PurposeOf(info, DocumentKind.Plan);

        Assert.DoesNotContain('\n', purpose);
        Assert.Equal(ProjectKinds.MaxPurposeLength, purpose.Length);
    }

    [Fact]
    public void The_new_fields_are_written_only_when_set_and_old_files_still_read()
    {
        var plain = JsonSerializer.Serialize(new ProjectKindSetting("Planovi"));
        Assert.DoesNotContain("purpose", plain);
        Assert.DoesNotContain("icon", plain);
        Assert.DoesNotContain("color", plain);

        var old = JsonSerializer.Deserialize<ProjectKindSetting>("""{"enabled":true,"folder":"plans","label":"Planovi","order":2}""")!;
        Assert.Null(old.Icon);
        Assert.Null(old.Color);
        Assert.Null(old.Purpose);

        var round = JsonSerializer.Deserialize<ProjectKindSetting>(
            JsonSerializer.Serialize(new ProjectKindSetting(Icon: "flag", Color: "#112233", Purpose: "p")))!;
        Assert.Equal(("flag", "#112233", "p"), (round.Icon, round.Color, round.Purpose));
    }
}
