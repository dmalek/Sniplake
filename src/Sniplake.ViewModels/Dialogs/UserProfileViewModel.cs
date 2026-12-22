using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;

namespace Sniplake.ViewModels.Dialogs;

/// <summary>Edits the user profile: name and email (both optional); the id is kept but not shown.</summary>
public sealed partial class UserProfileViewModel : ObservableObject
{
    private readonly Guid _id;

    public UserProfileViewModel(UserProfile profile)
    {
        _id = profile.Id == Guid.Empty ? Guid.NewGuid() : profile.Id;
        _name = profile.Name;
        _email = profile.Email;
    }

    public string Title => Loc.T("user.editTitle");

    public string NameLabel => Loc.T("user.namePrompt");

    public string EmailLabel => Loc.T("user.emailPrompt");

    public string EmailInvalidText => Loc.T("user.emailInvalid");

    public string OkLabel => Loc.T("common.ok");

    public string CancelLabel => Loc.T("common.cancel");

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmailError))]
    private string _email;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmailError))]
    private bool _emailChecked;

    /// <summary>True after an attempt to accept an invalid address; cleared again as soon as the address is edited.</summary>
    public bool HasEmailError => EmailChecked && !UserProfile.IsValidEmail(Email);

    partial void OnEmailChanged(string value) => EmailChecked = false;

    /// <summary>The profile entered (same id, trimmed fields), or null with the error shown when the email is not valid.</summary>
    public UserProfile? TryBuild()
    {
        var email = Email.Trim();
        if (!UserProfile.IsValidEmail(email))
        {
            EmailChecked = true;
            OnPropertyChanged(nameof(HasEmailError));
            return null;
        }

        return new UserProfile { Id = _id, Name = Name.Trim(), Email = email };
    }
}
