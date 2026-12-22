namespace Sniplake.Core.Storage;

/// <summary>
/// An activity a project belongs to (software development, research...): a named list of the document kinds that usually go with it,
/// in the order they are shown. It is only a starting point when a project is created; afterwards the kinds are chosen freely and
/// the kinds in <c>.sniplake-project.json</c> are the truth (the profile key is kept for information).
/// </summary>
/// <param name="Key">Stored in <c>.sniplake-project.json</c>; never renamed. The UI texts are <c>profile.{key}</c> and <c>profile.{key}.desc</c>.</param>
/// <param name="Kinds">The kinds of the activity, in their order.</param>
public sealed record ProjectProfile(string Key, IReadOnlyList<DocumentKind> Kinds)
{
    /// <summary>Key of the localized name.</summary>
    public string LabelKey => $"profile.{Key}";

    /// <summary>Key of the localized description.</summary>
    public string DescriptionKey => $"profile.{Key}.desc";
}

/// <summary>The activities a new project can start from.</summary>
public static class ProjectProfiles
{
    /// <summary>All activities; the first is the default.</summary>
    public static IReadOnlyList<ProjectProfile> All { get; } =
    [
        new("general", [DocumentKind.Note, DocumentKind.Plan, DocumentKind.Summary]),
        new("software",
        [
            DocumentKind.Note, DocumentKind.Analysis, DocumentKind.Specification,
            DocumentKind.Plan, DocumentKind.Decision, DocumentKind.Summary,
        ]),
        new("management",
        [
            DocumentKind.Note, DocumentKind.Plan, DocumentKind.Meeting,
            DocumentKind.Risk, DocumentKind.Decision, DocumentKind.Summary,
        ]),
        new("research",
        [
            DocumentKind.Note, DocumentKind.Source, DocumentKind.Analysis,
            DocumentKind.Decision, DocumentKind.Summary,
        ]),
        new("operations",
        [
            DocumentKind.Note, DocumentKind.Runbook, DocumentKind.Incident,
            DocumentKind.Decision, DocumentKind.Summary,
        ]),
        new("legal",
        [
            DocumentKind.Note, DocumentKind.Regulation, DocumentKind.Analysis,
            DocumentKind.Decision, DocumentKind.Summary,
        ]),
    ];

    /// <summary>The activity a new project starts with.</summary>
    public static ProjectProfile Default => All[0];

    /// <summary>The activity with the key (whatever the letter case), or null for no key or an unknown one (a project made before activities, or by a newer version).</summary>
    public static ProjectProfile? Find(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : All.FirstOrDefault(p => p.Key.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The kinds of an activity first, in its order, then every other kind in the default order: the order a new project gets.</summary>
    public static IReadOnlyList<DocumentKind> OrderFor(ProjectProfile profile) =>
        profile.Kinds.Concat(DocumentKinds.Ordered.Except(profile.Kinds)).ToList();
}
