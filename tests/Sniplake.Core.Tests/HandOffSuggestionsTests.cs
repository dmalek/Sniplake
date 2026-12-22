using Sniplake.Core.Models;
using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class HandOffSuggestionsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "sniplake-suggestions-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // Each workspace is a root folder of its own.
    private string Root(string workspace = "w1") => Path.Combine(_directory, workspace);

    private string FileOf(string workspace = "w1") => Path.Combine(Root(workspace), ".sniplake", HandOffSuggestions.FileName);

    private HandOffSuggestions Create(string workspace = "w1")
    {
        Directory.CreateDirectory(Root(workspace));
        var suggestions = new HandOffSuggestions();
        suggestions.Use(Root(workspace));
        return suggestions;
    }

    [Fact]
    public void Nothing_is_suggested_before_anything_is_recorded_and_no_file_is_made()
    {
        var suggestions = Create();

        Assert.Empty(suggestions.Purposes("CRM"));
        Assert.Empty(suggestions.Places());
        Assert.False(File.Exists(FileOf()));
    }

    [Fact]
    public void The_most_recent_value_comes_first_and_repeats_are_not_doubled()
    {
        var suggestions = Create();

        suggestions.Record("CRM", new HandOff("Review", "Marko", false));
        suggestions.Record("CRM", new HandOff("Development", "Ivan", true));
        suggestions.Record("CRM", new HandOff("review", "marko", false));

        Assert.Equal(["review", "Development"], suggestions.Purposes("CRM"));
        Assert.Equal(["marko", "Ivan"], suggestions.Places());
    }

    [Theory]
    [InlineData("https://jira.in2.hr/projects/IGEAPIS/issues/IGEAPIS-1422?filter=", true)]
    [InlineData("HTTP://x.com", true)]
    [InlineData("Confluence https://x.com/p/1", true)]
    [InlineData(@"C:\Docs\plan.md", true)]
    [InlineData("d:/Docs", true)]
    [InlineData(@"\\server\share\plan", true)]
    [InlineData("/home/marko/docs", true)]
    [InlineData("Marko", false)]
    [InlineData("Confluence", false)]
    [InlineData("Marko / Ivan", false)]
    public void Links_and_paths_are_recognised(string place, bool linkOrPath)
    {
        Assert.Equal(linkOrPath, HandOffSuggestions.IsLinkOrPath(place));
    }

    [Fact]
    public void Links_and_paths_are_not_remembered_but_other_places_are()
    {
        var suggestions = Create();

        suggestions.Record("CRM", new HandOff("Review", "https://x.com/wiki/pages/111", false));
        suggestions.Record("CRM", new HandOff("Review", @"C:\Docs\plan.md", false));
        suggestions.Record("CRM", new HandOff("Review", "Marko", false));

        Assert.Equal(["Marko"], suggestions.Places());
        Assert.Equal(["Review"], suggestions.Purposes("CRM")); // the purpose is still remembered
    }

    [Fact]
    public void Links_saved_earlier_are_dropped_when_loaded()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileOf())!);
        File.WriteAllText(FileOf(), """{"purposes":{},"places":["https://x.com/p/3","Marko","C:\\Docs"]}""");
        var suggestions = Create();

        Assert.Equal(["Marko"], suggestions.Places());
    }

    [Fact]
    public void Purposes_are_per_project_and_places_are_shared()
    {
        var suggestions = Create();

        suggestions.Record("CRM", new HandOff("Review", "Marko", false));
        suggestions.Record("ERP", new HandOff("Documentation", "Confluence", false));

        Assert.Equal(["Review"], suggestions.Purposes("crm"));
        Assert.Equal(["Documentation"], suggestions.Purposes("ERP"));
        Assert.Equal(["Confluence", "Marko"], suggestions.Places());
    }

    [Fact]
    public void Empty_parts_are_not_remembered_and_do_not_create_a_file()
    {
        var suggestions = Create();

        suggestions.Record("CRM", new HandOff(" ", "", true));

        Assert.Empty(suggestions.Purposes("CRM"));
        Assert.Empty(suggestions.Places());
        Assert.False(File.Exists(FileOf()));
    }

    [Fact]
    public void Each_list_is_limited()
    {
        var suggestions = Create();

        for (var i = 0; i < HandOffSuggestions.MaxPerList + 10; i++)
        {
            suggestions.Record("CRM", new HandOff("p" + i, "t" + i, false));
        }

        Assert.Equal(HandOffSuggestions.MaxPerList, suggestions.Purposes("CRM").Count);
        Assert.Equal(HandOffSuggestions.MaxPerList, suggestions.Places().Count);
        Assert.Equal("p" + (HandOffSuggestions.MaxPerList + 9), suggestions.Purposes("CRM")[0]);
    }

    [Fact]
    public void Values_are_kept_between_runs_and_per_workspace()
    {
        Create("w1").Record("CRM", new HandOff("Review", "Marko", false));

        Assert.Equal(["Review"], Create("w1").Purposes("CRM"));
        Assert.Equal(["Marko"], Create("w1").Places());
        Assert.Empty(Create("w2").Places());
    }

    [Fact]
    public void An_unreadable_file_starts_over()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileOf())!);
        File.WriteAllText(FileOf(), "{ not json");
        var suggestions = Create();

        Assert.Empty(suggestions.Places());
        suggestions.Record("CRM", new HandOff(null, "Marko", false));
        Assert.Equal(["Marko"], Create().Places());
    }

    [Fact]
    public void Without_a_workspace_nothing_is_written()
    {
        var suggestions = new HandOffSuggestions();
        suggestions.Use(null);

        suggestions.Record("CRM", new HandOff("Review", "Marko", false));

        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void The_file_is_in_the_meta_folder_of_the_root_and_a_missing_root_is_not_created()
    {
        Create().Record("CRM", new HandOff("Review", "Marko", false));
        Assert.True(File.Exists(FileOf()));

        var gone = new HandOffSuggestions();
        gone.Use(Root("gone"));
        gone.Record("CRM", new HandOff("Review", "Marko", false));

        Assert.False(Directory.Exists(Root("gone")));
    }
}
