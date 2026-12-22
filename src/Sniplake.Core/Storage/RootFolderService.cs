using System.Text;

namespace Sniplake.Core.Storage;

public sealed class RootFolderService : IRootFolderService
{
    public const string ProjectsFolder = "projects";
    public const string TemplatesFolder = "templates";
    public const string ActionsFolder = "actions";

    /// <summary>
    /// Hidden folder at the root for what belongs to the workspace but is neither a document nor a setting of the app
    /// (remembered suggestions and the like); it keeps such files out of the root itself. Created only when something is saved.
    /// </summary>
    public const string MetaFolder = ".sniplake";

    /// <summary>
    /// Marker at the root that says "this folder is a Sniplake workspace". Created with the structure (an older workspace
    /// gets it at the next start); unknown fields are never read or rewritten, so it can grow later without a migration.
    /// </summary>
    public const string WorkspaceFileName = ".sniplake-workspace.json";

    public const string DefaultTemplateFileName = "default.md";

    /// <summary>Text of the built-in "Default" template.</summary>
    public const string DefaultTemplateText =
        "---\n" +
        "_name: Default\n" +
        "_title: \"{{title}}\"\n" +
        "_tags: []\n" +
        "_created: \"{{now}}\"\n" +
        "_updated: \"{{now}}\"\n" +
        "---\n" +
        "\n" +
        "{{content}}\n";

    public bool Exists(string rootPath) =>
        !string.IsNullOrWhiteSpace(rootPath) && Directory.Exists(rootPath);

    public async Task EnsureStructureAsync(string rootPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Path.IsPathFullyQualified(rootPath))
        {
            throw new ArgumentException("Root path must be an absolute path.", nameof(rootPath));
        }

        foreach (var name in new[] { ProjectsFolder, TemplatesFolder, ActionsFolder })
        {
            Directory.CreateDirectory(Path.Combine(rootPath, name));
        }

        var markerPath = Path.Combine(rootPath, WorkspaceFileName);
        if (!File.Exists(markerPath))
        {
            var created = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ssK", System.Globalization.CultureInfo.InvariantCulture);
            await File.WriteAllTextAsync(markerPath, $"{{\n  \"version\": 1,\n  \"created\": \"{created}\"\n}}\n", new UTF8Encoding(false), cancellationToken);
        }

        var templatePath = Path.Combine(rootPath, TemplatesFolder, DefaultTemplateFileName);
        if (!File.Exists(templatePath))
        {
            await File.WriteAllTextAsync(templatePath, DefaultTemplateText, new UTF8Encoding(false), cancellationToken);
        }

        // The templates of the document kinds are not created here: a project writes them when it turns the kind on.
    }
}
