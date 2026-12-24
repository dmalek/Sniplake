using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Onboarding;

/// <summary>One document of the example project: its title, kind, status and Markdown text; a document that is <c>Out</c> also says who has it and why.</summary>
public sealed record SampleDocumentContent(string Title, DocumentKind Kind, DocumentStatus Status, string Body, HandOff? HandOff = null);

/// <summary>
/// The example project of the first run, read from the Markdown files embedded in Sniplake.Core
/// (<c>Onboarding/SampleProject/{language}/</c>): <c>project.md</c> gives the name and description, every other file is one document
/// (created in the order of the file names). A file starts with a small header between <c>---</c> lines: <c>title</c>, <c>kind</c> and <c>status</c>; for status <c>out</c> also <c>outFor</c>, <c>outTo</c> and <c>outReturn</c> (true/false).
/// </summary>
public sealed record SampleProjectContent(string Name, string Description, IReadOnlyList<SampleDocumentContent> Documents)
{
    private const string ResourcePrefix = "Sniplake.Core.Onboarding.SampleProject.";
    private const string ProjectFile = "project.md";

    /// <summary>The example in the given language (the UI language by default); English when there is none for it.</summary>
    /// <exception cref="InvalidOperationException">The embedded files are missing or have a bad header.</exception>
    public static SampleProjectContent Load(string? language = null)
    {
        var code = Loc.Normalize(language ?? Loc.Language);
        var names = FilesOf(code);
        if (names.Count == 0)
        {
            code = Loc.DefaultLanguage;
            names = FilesOf(code);
        }

        var prefix = ResourcePrefix + code + ".";
        var project = Parse(Read(prefix + ProjectFile), prefix + ProjectFile);
        var documents = names
            .Where(n => !n.EndsWith("." + ProjectFile, StringComparison.Ordinal))
            .Select(n => ToDocument(Parse(Read(n), n), n))
            .ToList();
        return new(Field(project.Header, "name", prefix + ProjectFile), project.Header.GetValueOrDefault("description", string.Empty), documents);
    }

    private static List<string> FilesOf(string language)
    {
        var prefix = ResourcePrefix + language + ".";
        return typeof(SampleProjectContent).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static string Read(string resource)
    {
        using var stream = typeof(SampleProjectContent).Assembly.GetManifestResourceStream(resource)
                           ?? throw new InvalidOperationException($"The example file '{resource}' is missing from Sniplake.Core.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    private static (Dictionary<string, string> Header, string Body) Parse(string text, string resource)
    {
        var header = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!text.StartsWith("---\n", StringComparison.Ordinal) || text.IndexOf("\n---\n", 3, StringComparison.Ordinal) is not (>= 0 and var end))
        {
            throw new InvalidOperationException($"The example file '{resource}' has no header.");
        }

        foreach (var line in text[4..(end + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0)
            {
                header[line[..colon].Trim()] = line[(colon + 2)..].Trim();
            }
        }

        return (header, text[(end + 5)..]);
    }

    private static string Field(Dictionary<string, string> header, string key, string resource) =>
        header.TryGetValue(key, out var value) && value.Length > 0
            ? value
            : throw new InvalidOperationException($"The example file '{resource}' has no '{key}' in its header.");

    private static SampleDocumentContent ToDocument((Dictionary<string, string> Header, string Body) file, string resource)
    {
        if (!DocumentKinds.TryFromKey(Field(file.Header, "kind", resource), out var kind)
            || !DocumentStatusField.TryParse(Field(file.Header, "status", resource), out var status))
        {
            throw new InvalidOperationException($"The example file '{resource}' has an unknown kind or status.");
        }

        HandOff? handOff = status == DocumentStatus.Out
            ? new(file.Header.GetValueOrDefault("outFor"), file.Header.GetValueOrDefault("outTo"),
                string.Equals(file.Header.GetValueOrDefault("outReturn"), "true", StringComparison.OrdinalIgnoreCase))
            : null;
        return new(Field(file.Header, "title", resource), kind, status, file.Body, handOff);
    }
}
