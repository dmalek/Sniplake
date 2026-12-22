using System.Text.Json;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>A project kept outside the workspace is offered like any other, under its name; its folder is never shown.</summary>
public class ExternalProjectTests : IDisposable
{
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "SniplakeMcpOutside-" + Guid.NewGuid().ToString("N"), "Erp");
    private readonly McpTestEnvironment _env = new(focusedProject: "");

    public ExternalProjectTests()
    {
        Directory.CreateDirectory(_outside);
        WorkspaceMarker.WriteProjectsAsync(_env.Root, [new WorkspaceProjectEntry("ERP", _outside)]).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _env.Dispose();
        try
        {
            Directory.Delete(Path.GetDirectoryName(_outside)!, recursive: true);
        }
        catch (IOException)
        {
            // best effort
        }
    }

    private async Task AddAsync(string folder, string title, string content)
    {
        var paths = new RootFolderPaths();
        paths.Set(_env.Root);
        paths.Locations.Set([new ExternalProject("ERP", _outside)]);
        await new DocumentRepository(FolderPathResolver.ForProjects(paths), new DocumentSerializer())
            .SaveAsync(new Document { FolderPath = folder, Title = title, Content = content });
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public async Task The_project_is_listed_next_to_the_ones_in_the_workspace_without_its_folder()
    {
        Directory.CreateDirectory(Path.Combine(_env.Root, "projects", "CRM"));

        var answer = await new WorkspaceTools(_env.Context).GetWorkspace();

        Assert.Equal(["CRM", "ERP"], Parse(answer).GetProperty("projects").EnumerateArray().Select(p => p.GetString()).ToList());
        Assert.DoesNotContain(Path.GetDirectoryName(_outside)!.Replace("\\", "\\\\"), answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task With_the_project_in_focus_its_documents_are_found_and_nothing_names_a_folder()
    {
        await AddAsync("ERP/Plans", "Plan uvođenja", "tajni sadržaj");
        _env.WriteWorkspace(w => w.McpFocusedProject = "ERP");

        var answer = await new DocumentTools(_env.Context).SearchDocuments("uvođenja");

        Assert.Contains("Plan uvođenja", answer);
        Assert.DoesNotContain(Path.GetDirectoryName(_outside)!.Replace("\\", "\\\\"), answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_env.SettingsPath.Replace("\\", "\\\\"), answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_project_the_user_switched_off_is_not_offered()
    {
        Directory.CreateDirectory(Path.Combine(_env.Root, "projects", "CRM"));
        await WorkspaceMarker.WriteProjectsAsync(_env.Root, [new WorkspaceProjectEntry("ERP", _outside), new WorkspaceProjectEntry("CRM", Enabled: false)]);

        var answer = await new WorkspaceTools(_env.Context).GetWorkspace();

        Assert.Equal(["ERP"], Parse(answer).GetProperty("projects").EnumerateArray().Select(p => p.GetString()).ToList());
    }

    [Fact]
    public async Task A_project_whose_folder_is_gone_is_not_offered()
    {
        Directory.Delete(_outside, recursive: true);

        var answer = await new WorkspaceTools(_env.Context).GetWorkspace();

        Assert.Empty(Parse(answer).GetProperty("projects").EnumerateArray());
    }
}
