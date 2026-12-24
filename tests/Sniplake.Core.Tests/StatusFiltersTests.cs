using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class StatusFiltersTests
{
    [Theory]
    [InlineData(DocumentStatus.Draft, false, true)]
    [InlineData(DocumentStatus.Editing, false, true)]
    [InlineData(DocumentStatus.Done, false, true)]
    [InlineData(DocumentStatus.Out, true, true)]
    [InlineData(DocumentStatus.Out, false, false)]
    [InlineData(DocumentStatus.Obsolete, false, false)]
    public void Open_hides_the_closed_documents(DocumentStatus status, bool expectReturn, bool passes)
    {
        Assert.Equal(passes, StatusFilters.Matches(StatusFilters.NotClosed, status, expectReturn));
    }

    [Theory]
    [InlineData(DocumentStatus.Draft, false, true)]
    [InlineData(DocumentStatus.Editing, false, true)]
    [InlineData(DocumentStatus.Done, false, true)]
    [InlineData(DocumentStatus.Out, true, true)]
    [InlineData(DocumentStatus.Out, false, true)]
    [InlineData(DocumentStatus.Obsolete, false, false)]
    [InlineData(DocumentStatus.Obsolete, true, false)]
    public void Open_and_finished_hides_only_the_obsolete_documents(DocumentStatus status, bool expectReturn, bool passes)
    {
        Assert.Equal(passes, StatusFilters.Matches(StatusFilters.NotObsolete, status, expectReturn));
    }

    [Fact]
    public void An_empty_filter_lets_everything_through_and_a_status_key_only_that_status()
    {
        Assert.True(StatusFilters.Matches("", DocumentStatus.Obsolete, false));
        Assert.True(StatusFilters.Matches("out", DocumentStatus.Out, false));
        Assert.False(StatusFilters.Matches("out", DocumentStatus.Done, false));
    }

    [Theory]
    [InlineData(null, false, "!obsolete")]
    [InlineData(null, true, "")]
    [InlineData("", false, "")]
    [InlineData("!out", true, "!out")]
    [InlineData("!obsolete", false, "!obsolete")]
    [InlineData("Done", false, "done")]
    [InlineData("nonsense", true, "")]
    [InlineData("nonsense", false, "!obsolete")]
    public void The_default_filter_is_the_stored_choice_or_what_the_old_setting_said(string? stored, bool legacyAnyStatus, string expected)
    {
        Assert.Equal(expected, StatusFilters.Resolve(stored, legacyAnyStatus));
    }
}
