namespace Sniplake.Core.Settings;

/// <summary>
/// The profile of the person using Sniplake, available to the whole application (for example to sign what they create).
/// Set from settings by the settings applier; does not store anything itself.
/// </summary>
public sealed class CurrentUser : Models.IDocumentAuthor
{
    private volatile string _name = string.Empty;
    private volatile string _email = string.Empty;
    private Guid _id = Guid.Empty;

    /// <summary>Trimmed name; empty when the user has not introduced themselves.</summary>
    public string Name => _name;

    public bool HasName => _name.Length > 0;

    /// <summary>Trimmed email; empty when not given.</summary>
    public string Email => _email;

    /// <summary>The user's id; <see cref="Guid.Empty"/> until the profile is saved for the first time.</summary>
    public Guid Id => _id;

    /// <summary>Raised (on the thread that called <see cref="Apply"/>) when the id, name or email changed.</summary>
    public event EventHandler? Changed;

    public void Apply(UserProfile? profile)
    {
        var name = profile?.Name?.Trim() ?? string.Empty;
        var email = profile?.Email?.Trim() ?? string.Empty;
        var id = profile?.Id ?? Guid.Empty;
        if (name == _name && email == _email && id == _id)
        {
            return;
        }

        _name = name;
        _email = email;
        _id = id;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
