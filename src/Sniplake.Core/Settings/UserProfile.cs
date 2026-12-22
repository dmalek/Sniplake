using System.Net.Mail;

namespace Sniplake.Core.Settings;

/// <summary>Who works in Sniplake: a stable id, a name and an email. Name and email are optional: an empty profile is valid.</summary>
public sealed class UserProfile
{
    /// <summary>Stable identity of the user. <see cref="Guid.Empty"/> until the profile is first saved (see <see cref="EnsureId"/>).</summary>
    public Guid Id { get; set; } = Guid.Empty;

    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    /// <summary>Generates the id if the profile has none yet; an existing id is never changed.</summary>
    public void EnsureId()
    {
        if (Id == Guid.Empty)
        {
            Id = Guid.NewGuid();
        }
    }

    /// <summary>True for an empty address or one that looks like a single valid email address.</summary>
    public static bool IsValidEmail(string? email)
    {
        var text = email?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return true;
        }

        return MailAddress.TryCreate(text, out var address) && address.Address == text && text.Contains('@');
    }
}
