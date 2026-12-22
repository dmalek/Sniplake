using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class CurrentUserTests
{
    [Fact]
    public void Starts_without_a_name()
    {
        var user = new CurrentUser();
        Assert.False(user.HasName);
        Assert.Equal(string.Empty, user.Name);
    }

    [Fact]
    public void Apply_trims_the_name_and_raises_Changed_once()
    {
        var user = new CurrentUser();
        var raised = 0;
        user.Changed += (_, _) => raised++;

        user.Apply(new UserProfile { Name = "  Ana  " });
        user.Apply(new UserProfile { Name = "Ana" });

        Assert.Equal("Ana", user.Name);
        Assert.True(user.HasName);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Apply_takes_id_and_trimmed_email_and_raises_Changed_when_they_change()
    {
        var user = new CurrentUser();
        var raised = 0;
        user.Changed += (_, _) => raised++;
        var id = Guid.NewGuid();

        user.Apply(new UserProfile { Id = id, Email = " ana@example.com " });
        user.Apply(new UserProfile { Id = id, Email = "ana@example.com" });

        Assert.Equal(id, user.Id);
        Assert.Equal("ana@example.com", user.Email);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void EnsureId_generates_once_and_keeps_an_existing_id()
    {
        var profile = new UserProfile();
        Assert.Equal(Guid.Empty, profile.Id);

        profile.EnsureId();
        var first = profile.Id;
        profile.EnsureId();

        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal(first, profile.Id);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("ana@example.com", true)]
    [InlineData("ana", false)]
    [InlineData("Ana <ana@example.com>", false)]
    [InlineData("a@b.c, d@e.f", false)]
    public void IsValidEmail_accepts_empty_or_a_single_address(string email, bool expected)
    {
        Assert.Equal(expected, UserProfile.IsValidEmail(email));
    }

    [Fact]
    public void Settings_without_a_profile_deserialize_to_an_empty_one()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.Equal(string.Empty, settings.Profile.Name);
    }
}
