using System.Text.Json;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>A project can turn some statuses off: the assistant sees the ones in use and a new document starts with the first.</summary>
public class ProjectStatusToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static async Task<McpTestEnvironment> NewEnvironmentAsync(params DocumentStatus[] statuses)
    {
        var env = new McpTestEnvironment(focusedProject: "");
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = true;
            s.McpAllowEdit = true;
        });
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Notes"));
        var info = new ProjectInfoService(env.Paths);
        await info.SetAsync("CRM", new ProjectInfo("CRM"));
        await info.SetStatusesAsync("CRM", statuses);
        await new ProjectFocusTools(env.Context).FocusProject("CRM");
        return env;
    }

    [Fact]
    public async Task The_workspace_lists_the_statuses_the_focused_project_uses()
    {
        using var env = await NewEnvironmentAsync(DocumentStatus.Out);

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());

        var statuses = workspace.GetProperty("focus").GetProperty("statuses").EnumerateArray().Select(s => s.GetString()).ToList();
        Assert.Equal(["editing", "done", "out"], statuses);
    }

    [Fact]
    public async Task A_new_document_starts_as_editing_when_the_project_does_not_use_draft()
    {
        using var env = await NewEnvironmentAsync(DocumentStatus.Out);

        var created = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Prvi", "tekst", folder: "Notes", complete: false));

        Assert.Equal("editing", created.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_new_document_starts_as_draft_when_the_project_uses_every_status()
    {
        using var env = await NewEnvironmentAsync(ProjectStatuses.All.ToArray());

        var created = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Prvi", "tekst", folder: "Notes", complete: false));

        Assert.Equal("draft", created.GetProperty("status").GetString());
    }
}
