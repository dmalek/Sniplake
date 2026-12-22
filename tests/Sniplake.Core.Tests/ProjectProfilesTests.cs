using System.Text.Json;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>The activities a project can start from: a named list of document kinds in an order.</summary>
public class ProjectProfilesTests
{
    [Fact]
    public void Keys_are_unique_and_every_profile_has_kinds_without_repeats()
    {
        var keys = ProjectProfiles.All.Select(p => p.Key).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(keys, key => Assert.Matches("^[a-z][a-z0-9-]*$", key));
        Assert.All(ProjectProfiles.All, p =>
        {
            Assert.NotEmpty(p.Kinds);
            Assert.Equal(p.Kinds.Count, p.Kinds.Distinct().Count());
            Assert.All(p.Kinds, kind => Assert.NotNull(DocumentKinds.Of(kind))); // every kind has a definition
        });
    }

    [Fact]
    public void Every_kind_belongs_to_at_least_one_activity()
    {
        var used = ProjectProfiles.All.SelectMany(p => p.Kinds).ToHashSet();

        Assert.DoesNotContain(Enum.GetValues<DocumentKind>(), kind => !used.Contains(kind));
    }

    [Fact]
    public void The_default_activity_is_general_and_is_what_a_new_project_starts_with()
    {
        Assert.Equal("general", ProjectProfiles.Default.Key);
        Assert.Equal([DocumentKind.Note, DocumentKind.Plan, DocumentKind.Summary], ProjectProfiles.Default.Kinds);
        Assert.Equal(ProjectProfiles.Default.Kinds, DocumentKinds.ForNewProject);
    }

    [Fact]
    public void Software_development_has_the_six_original_kinds()
    {
        Assert.Equal(
            [DocumentKind.Note, DocumentKind.Analysis, DocumentKind.Specification, DocumentKind.Plan, DocumentKind.Decision, DocumentKind.Summary],
            ProjectProfiles.Find("software")!.Kinds);
    }

    [Fact]
    public void Find_ignores_letter_case_and_returns_null_for_nothing_or_an_unknown_key()
    {
        Assert.Equal("legal", ProjectProfiles.Find(" Legal ")!.Key);
        Assert.Null(ProjectProfiles.Find(null));
        Assert.Null(ProjectProfiles.Find("astrology"));
    }

    [Fact]
    public void The_order_of_a_new_project_puts_the_kinds_of_the_activity_first_and_keeps_every_kind_once()
    {
        foreach (var profile in ProjectProfiles.All)
        {
            var order = ProjectProfiles.OrderFor(profile);

            Assert.Equal(profile.Kinds, order.Take(profile.Kinds.Count).ToList());
            Assert.Equal(DocumentKinds.Ordered.Count, order.Count);
            Assert.Equal(order.Count, order.Distinct().Count());
        }
    }

    [Fact]
    public void Every_activity_has_its_name_and_description_in_every_language()
    {
        foreach (var language in Loc.Languages)
        {
            var strings = Loc.GetStrings(language.Code);
            foreach (var profile in ProjectProfiles.All)
            {
                Assert.True(strings.ContainsKey(profile.LabelKey), $"{language.Code}: {profile.LabelKey}");
                Assert.True(strings.ContainsKey(profile.DescriptionKey), $"{language.Code}: {profile.DescriptionKey}");
            }
        }
    }

    [Fact]
    public void The_profile_is_written_only_when_set_and_old_files_still_read()
    {
        Assert.DoesNotContain("profile", JsonSerializer.Serialize(new ProjectInfo("P")));

        var old = JsonSerializer.Deserialize<ProjectInfo>("""{"name":"P","description":"","version":1}""")!;
        Assert.Null(old.Profile);

        var round = JsonSerializer.Deserialize<ProjectInfo>(JsonSerializer.Serialize(new ProjectInfo("P", Profile: "research")))!;
        Assert.Equal("research", round.Profile);
    }
}
