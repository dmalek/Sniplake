using Sniplake.Core.Settings;
using Sniplake.ViewModels.Dialogs;
using Xunit;

namespace Sniplake.ViewModels.Tests;

public class UserProfileViewModelTests
{
    [Fact]
    public void Build_trims_fields_and_keeps_the_id()
    {
        var id = Guid.NewGuid();
        var vm = new UserProfileViewModel(new UserProfile { Id = id, Name = "Ana", Email = "" }) { Name = "  Ana K  ", Email = " ana@example.com " };

        var result = vm.TryBuild();

        Assert.NotNull(result);
        Assert.Equal(id, result!.Id);
        Assert.Equal("Ana K", result.Name);
        Assert.Equal("ana@example.com", result.Email);
    }

    [Fact]
    public void Invalid_email_is_refused_until_edited()
    {
        var vm = new UserProfileViewModel(new UserProfile()) { Email = "nope" };

        Assert.Null(vm.TryBuild());
        Assert.True(vm.HasEmailError);

        vm.Email = "ana@example.com";
        Assert.False(vm.HasEmailError);
    }

    [Fact]
    public void Empty_profile_is_valid_and_gets_an_id()
    {
        var result = new UserProfileViewModel(new UserProfile()).TryBuild();

        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result!.Id);
    }
}
