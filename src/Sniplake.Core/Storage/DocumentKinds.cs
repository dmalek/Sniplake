using Sniplake.Core.Localization;

namespace Sniplake.Core.Storage;

/// <summary>
/// The kind of a project document. It is kept in the document's own <c>_kind</c> field (see <see cref="Models.DocumentKindField"/>); a
/// document without it has no kind. Every value needs a <see cref="KindDefinition"/> in <see cref="DocumentKinds"/> (a test checks it).
/// </summary>
public enum DocumentKind
{
    Analysis,
    Plan,
    Summary,
    Decision,
    Note,
    Specification,
    Meeting,
    Risk,
    Source,
    Runbook,
    Incident,
    Regulation,
}

/// <summary>
/// Everything fixed about one document kind: key in <c>.sniplake-project.json</c>, what it is for (English, for the
/// MCP server; the UI has its own translated text), whether it has a template file of its own, its default icon and colour. Which kinds a project starts with is decided by its activity (<see cref="ProjectProfiles"/>).
/// </summary>
/// <param name="Kind">The enum value this describes.</param>
/// <param name="Key">Key in <c>.sniplake-project.json</c> and for the assistant. Never renamed: projects store it.</param>
/// <param name="Purpose">What the kind is for, in English.</param>
/// <param name="HasTemplate">Whether the kind has a built-in template (embedded <c>KindTemplates/{language}/{key}.md</c>); Documents use the default template.</param>
/// <param name="Icon">Default icon, a key from <see cref="KindIcons.All"/>; the project can choose another.</param>
/// <param name="Color">Default colour (<c>#RRGGBB</c>); the project can choose another.</param>
public sealed record KindDefinition(
    DocumentKind Kind, string Key, string Purpose, bool HasTemplate, string Icon, string Color);

/// <summary>
/// Fixed facts about the document kinds. All of them come from <see cref="Definitions"/>, one entry per enum value, with no
/// fallback: a kind without a definition fails loudly instead of quietly behaving like another one.
/// </summary>
public static class DocumentKinds
{
    /// <summary>All kinds in their default order (the user can reorder them per project): Documents, Analysis, Specification, Plans, Decisions, Summaries, then the kinds of the other activities.</summary>
    public static IReadOnlyList<KindDefinition> Definitions { get; } =
    [
        new(DocumentKind.Note, "note",
            "collecting information, ideas and notes; the default template, no fixed structure",
            HasTemplate: false, Icon: "note", Color: "#1F9D55"),
        new(DocumentKind.Analysis, "analysis",
            "analysis of the problem, requirements and business rules (question, findings, options, conclusion)",
            HasTemplate: true, Icon: "document-search", Color: "#2F7CF6"),
        new(DocumentKind.Specification, "specification",
            "defining what the system should do (purpose, requirements, constraints, acceptance criteria)",
            HasTemplate: true, Icon: "document-list", Color: "#7C5CFC"),
        new(DocumentKind.Plan, "plan",
            "how it will be implemented: goal, steps as a task list, open questions; work for a developer",
            HasTemplate: true, Icon: "task-list", Color: "#F08A24"),
        new(DocumentKind.Decision, "decision",
            "decisions made during implementation and the reasons for deviating from the plan (context, options, decision, consequences)",
            HasTemplate: true, Icon: "checkmark-starburst", Color: "#D6409F"),
        new(DocumentKind.Summary, "summary",
            "results, final review and lessons learned (what was done, deviations from the plan, open items)",
            HasTemplate: true, Icon: "checkmark-circle", Color: "#0EA5A4"),
        new(DocumentKind.Meeting, "meeting",
            "record of a meeting: participants, agenda, discussion, decisions and action items",
            HasTemplate: true, Icon: "calendar", Color: "#0891B2"),
        new(DocumentKind.Risk, "risk",
            "a risk to the project: description, likelihood and impact, mitigation, owner and status",
            HasTemplate: true, Icon: "warning", Color: "#EAB308"),
        new(DocumentKind.Source, "source",
            "a source or reference being studied: what it is, summary, key points and why it matters",
            HasTemplate: true, Icon: "book", Color: "#9333EA"),
        new(DocumentKind.Runbook, "runbook",
            "a step-by-step procedure for operating or recovering something: prerequisites, steps, verification, rollback",
            HasTemplate: true, Icon: "clipboard-task", Color: "#84CC16"),
        new(DocumentKind.Incident, "incident",
            "an incident and how it was handled: summary, timeline, impact, root cause, resolution, follow-up",
            HasTemplate: true, Icon: "flag", Color: "#E11D48"),
        new(DocumentKind.Regulation, "regulation",
            "a law, regulation or standard and what it means for us: reference, scope, obligations, impact, open questions",
            HasTemplate: true, Icon: "gavel", Color: "#6366F1"),
    ];

    private static readonly Dictionary<DocumentKind, KindDefinition> ByKind = Definitions.ToDictionary(d => d.Kind);

    /// <summary>All kinds in their default order.</summary>
    public static IReadOnlyList<DocumentKind> Ordered { get; } = Definitions.Select(d => d.Kind).ToList();

    /// <summary>The kinds a new project starts with: those of the default activity.</summary>
    public static IReadOnlyList<DocumentKind> ForNewProject => ProjectProfiles.Default.Kinds;

    /// <summary>The kinds that have a template of their own in <c>templates/</c> (Document uses the default template).</summary>
    public static IReadOnlyList<DocumentKind> Templated { get; } =
        Definitions.Where(d => d.HasTemplate).Select(d => d.Kind).ToList();

    /// <summary>The definition of a kind.</summary>
    /// <exception cref="InvalidOperationException">The kind has no definition (a bug: add it to <see cref="Definitions"/>).</exception>
    public static KindDefinition Of(DocumentKind kind) =>
        ByKind.TryGetValue(kind, out var definition)
            ? definition
            : throw new InvalidOperationException($"The document kind '{kind}' has no definition in DocumentKinds.Definitions.");

    /// <summary>Whether the kind has its own template file (Documents does not: its documents use the default template).</summary>
    public static bool HasTemplate(DocumentKind kind) => Of(kind).HasTemplate;

    /// <summary>Position of the kind in <see cref="Ordered"/> (its default index).</summary>
    public static int DefaultIndex(DocumentKind kind)
    {
        Of(kind);
        for (var i = 0; i < Ordered.Count; i++)
        {
            if (Ordered[i] == kind)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"The document kind '{kind}' is not in DocumentKinds.Ordered.");
    }

    public static string Key(DocumentKind kind) => Of(kind).Key;

    /// <summary>Reads a kind by its key (any letter case, surrounding spaces ignored); false for anything that is not one of the keys.</summary>
    public static bool TryFromKey(string? text, out DocumentKind kind)
    {
        var key = text?.Trim();
        foreach (var definition in Definitions)
        {
            if (definition.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                kind = definition.Kind;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>What the kind is for, in English and fixed (the MCP server tells it to the assistant; the UI has its own translated text).</summary>
    public static string Purpose(DocumentKind kind) => Of(kind).Purpose;

    /// <summary>Key of the localized default name shown in the UI.</summary>
    public static string LabelKey(DocumentKind kind) => $"kind.{Key(kind)}";

    /// <summary>File name of the kind's template in <c>templates/</c>.</summary>
    public static string TemplateFileName(DocumentKind kind) => Key(kind) + ".md";

    /// <summary>Whether a file in <c>templates/</c> is the template of a document kind (those cannot be deleted).</summary>
    public static bool IsKindTemplateFile(string fileName) =>
        Templated.Any(kind => TemplateFileName(kind).Equals(fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Text of the built-in template of a kind, written to <c>templates/</c> when the kind is turned on: in the given language
    /// (the UI language by default), English when there is none for it. The file name in <c>templates/</c> is the same in every language.
    /// </summary>
    /// <exception cref="InvalidOperationException">The kind has no template of its own, or the English resource is missing.</exception>
    public static string TemplateText(DocumentKind kind, string? language = null)
    {
        if (!HasTemplate(kind))
        {
            throw new InvalidOperationException($"The document kind '{kind}' has no template of its own.");
        }

        return ReadTemplate(kind, Loc.Normalize(language ?? Loc.Language))
               ?? ReadTemplate(kind, Loc.DefaultLanguage)
               ?? throw new InvalidOperationException($"The built-in template of '{kind}' is missing from Sniplake.Core.");
    }

    private static string? ReadTemplate(DocumentKind kind, string language)
    {
        using var stream = typeof(DocumentKinds).Assembly.GetManifestResourceStream(
            $"Sniplake.Core.Storage.KindTemplates.{language}.{TemplateFileName(kind)}");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n"); // the same text whatever the line endings of the checkout
    }
}
