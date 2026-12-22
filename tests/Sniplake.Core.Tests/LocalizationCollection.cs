namespace Sniplake.Core.Tests;

/// <summary>
/// <c>Loc</c> keeps the UI language in a static field. Tests that switch it (and every test that reads texts while another
/// one switches) must not run alongside other tests, so they share this collection, which runs alone.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LocalizationCollection
{
    public const string Name = "Localization";
}
