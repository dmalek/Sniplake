using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class McpActivityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static McpRequestEntry Entry(string tool, TimeSpan ago, string workspace = "Default", bool success = true, string client = "") =>
        new(Now - ago, tool, workspace, "", success, success ? "" : "refused", client);

    [Theory]
    [InlineData("create_document", McpActivityKind.Change)]
    [InlineData("update_document", McpActivityKind.Change)]
    [InlineData("import_document", McpActivityKind.Change)]
    [InlineData("create_folder", McpActivityKind.Change)]
    [InlineData("get_document", McpActivityKind.Read)]
    [InlineData("search_documents", McpActivityKind.Read)]
    [InlineData("focus_project", McpActivityKind.Read)]
    public void Classifies_tools_by_what_they_do(string tool, McpActivityKind expected) =>
        Assert.Equal(expected, McpActivity.Classify(tool));

    [Fact]
    public void Keeps_only_the_requests_of_the_workspace_in_their_order()
    {
        var entries = new[]
        {
            Entry("get_document", TimeSpan.FromMinutes(1), "Work"),
            Entry("search_documents", TimeSpan.FromMinutes(2), "Home"),
            Entry("update_document", TimeSpan.FromMinutes(3), "work"),
        };

        var result = McpActivity.ForWorkspace(entries, "Work");

        Assert.Equal(["get_document", "update_document"], result.Select(e => e.Tool));
    }

    [Fact]
    public void An_empty_workspace_name_keeps_everything() =>
        Assert.Equal(2, McpActivity.ForWorkspace([Entry("a", TimeSpan.Zero, "X"), Entry("b", TimeSpan.Zero, "Y")], "").Count);

    [Fact]
    public void Lists_each_client_once_newest_first_and_marks_the_recent_ones_active()
    {
        var entries = new[]
        {
            Entry("get_item", TimeSpan.FromMinutes(2), client: "Claude Code 2.0"),
            Entry("get_item", TimeSpan.FromMinutes(30), client: "Claude Desktop 1.0"),
            Entry("search_items", TimeSpan.FromMinutes(40), client: "Claude Code 2.0"),
            Entry("get_item", TimeSpan.FromMinutes(50)), // introduced itself with no name
            Entry("get_item", TimeSpan.FromHours(30), client: "Old client"),
        };

        var clients = McpActivity.Clients(entries, Now, TimeSpan.FromHours(24), TimeSpan.FromMinutes(5));

        Assert.Equal(["Claude Code 2.0", "Claude Desktop 1.0"], clients.Select(c => c.Name));
        Assert.Equal([true, false], clients.Select(c => c.Active));
    }

    [Fact]
    public void Focus_text_is_the_project_and_the_scope_path()
    {
        var info = new McpAccessInfo("Default", true, "SMIVen", "Analyses/Prijedlog Pravilnika.md", true, false, "mcp");

        Assert.Equal("SMIVen › Analyses › Prijedlog Pravilnika.md", info.FocusText);
        Assert.Equal("SMIVen", (info with { Scope = "" }).FocusText);
        Assert.Equal("", (info with { Project = "", Scope = "" }).FocusText);
    }

    [Fact]
    public void Access_follows_the_workspace_switch()
    {
        var workspace = new Workspace("Default", Path.GetTempPath()) { McpEnabled = true, McpAllowCreate = false, McpAllowEdit = true };
        var settings = new AppSettings { McpDocumentTag = "ai", Workspaces = [workspace], ActiveWorkspace = "Default" };

        var on = McpAccessInfo.From(settings);
        workspace.McpEnabled = false;
        var off = McpAccessInfo.From(settings);

        Assert.True(on.Enabled);
        Assert.True(on.AllowEdit);
        Assert.False(on.AllowCreate);
        Assert.Equal("ai", on.Tag);
        Assert.False(off.Enabled);
    }
}
