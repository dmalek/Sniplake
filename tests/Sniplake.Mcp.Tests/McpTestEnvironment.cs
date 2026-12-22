using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.Mcp;

namespace Sniplake.Mcp.Tests;

/// <summary>A throw-away workspace with its own settings file, so tests never touch the real %AppData%.</summary>
internal sealed class McpTestEnvironment : IDisposable
{
    private readonly string _folder;

    /// <param name="focusedProject">The project locked as the MCP focus; empty for a workspace without a focus.</param>
    public McpTestEnvironment(bool enabled = true, string focusedProject = ProjectName)
    {
        _folder = Path.Combine(Path.GetTempPath(), "SniplakeMcpTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);

        Root = Path.Combine(_folder, "root");
        SettingsPath = Path.Combine(_folder, "settings.json");

        foreach (var folder in new[] { "projects", "templates", "actions" })
        {
            Directory.CreateDirectory(Path.Combine(Root, folder));
        }
        if (focusedProject.Length > 0)
        {
            Directory.CreateDirectory(Path.Combine(Root, "projects", focusedProject));
        }
        File.WriteAllText(Path.Combine(Root, "templates", "default.md"), RootFolderService.DefaultTemplateText);

        WriteSettings(settings =>
        {
            settings.Workspaces = [new Workspace("Test", Root) { McpEnabled = enabled, McpAllowCreate = false, McpAllowEdit = false, McpFocusedProject = focusedProject }];
            settings.ActiveWorkspace = "Test";
        });

        Context = new McpContext(new McpOptions(RootOverride: null, SettingsPath));
        Paths = new RootFolderPaths();
        Paths.Set(Root);
        Repository = new DocumentRepository(
            new FolderPathResolver(() => Path.Combine(Paths.Projects, ProjectName), "project"), new DocumentSerializer(),
            pathsRelativeToProject: true);
    }

    /// <summary>The project the test workspace has in focus (locked) unless a test changes it.</summary>
    public const string ProjectName = "Proj";

    /// <summary>The folder of <see cref="ProjectName"/>: where <see cref="AddDocumentAsync"/> puts its documents.</summary>
    public string ProjectFolder => Path.Combine(Root, "projects", ProjectName);

    public string Root { get; }

    public string SettingsPath { get; }

    public McpContext Context { get; }

    public RootFolderPaths Paths { get; }

    public DocumentRepository Repository { get; }

    public void WriteSettings(Action<AppSettings> change)
    {
        var settings = new AppSettings { McpDocumentTag = "mcp" };
        if (File.Exists(SettingsPath))
        {
            settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Options)!;
        }
        change(settings);
        File.WriteAllText(SettingsPath, System.Text.Json.JsonSerializer.Serialize(settings, Options));
    }

    /// <summary>Changes the test workspace (the first one) in settings.json, e.g. its MCP permissions.</summary>
    public void WriteWorkspace(Action<Workspace> change) => WriteSettings(s => change(s.Workspaces[0]));

    public async Task<Document> AddDocumentAsync(string folder, string title, string content, params string[] tags)
    {
        var document = new Document { FolderPath = folder, Title = title, Content = content, Tags = [.. tags] };
        await Repository.SaveAsync(document);
        return document;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // best effort: a temp folder that cannot be removed does not fail a test
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
