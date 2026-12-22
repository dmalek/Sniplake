using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class ActionToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static void WriteAction(McpTestEnvironment env, string relativePath, string text)
    {
        var path = Path.Combine(env.Root, "actions", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public async Task List_actions_gives_name_title_and_folder_of_every_file_without_the_text()
    {
        using var env = new McpTestEnvironment();
        WriteAction(env, "Review.md", "---\n_title: Review\n---\nRead it closely.");
        WriteAction(env, "Plans/Make a plan.md", "---\n_title: Make a plan\n---\nWrite a plan.");

        var answer = await new ActionTools(env.Context).ListActions();
        var actions = Parse(answer).GetProperty("actions").EnumerateArray().ToList();

        Assert.Equal(["Make a plan", "Review"], actions.Select(a => a.GetProperty("name").GetString()).Order());
        Assert.Equal("Plans", actions.Single(a => a.GetProperty("title").GetString() == "Make a plan").GetProperty("folder").GetString());
        Assert.DoesNotContain("Read it closely", answer);
    }

    [Fact]
    public async Task List_actions_is_empty_without_actions()
    {
        using var env = new McpTestEnvironment();

        var actions = Parse(await new ActionTools(env.Context).ListActions()).GetProperty("actions");

        Assert.Equal(0, actions.GetArrayLength());
    }

    [Fact]
    public async Task Get_action_gives_the_instructions_by_name_or_by_title()
    {
        using var env = new McpTestEnvironment();
        WriteAction(env, "Plans/Make a plan.md", "---\n_title: Make a plan\n---\nWrite a plan.");
        var tools = new ActionTools(env.Context);

        var byName = Parse(await tools.GetAction("make a plan"));

        Assert.Equal("Write a plan.", byName.GetProperty("instructions").GetString());
        Assert.Equal("Make a plan", byName.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Get_action_with_an_unknown_name_is_refused_without_a_path()
    {
        using var env = new McpTestEnvironment();

        var ex = await Assert.ThrowsAsync<McpException>(() => new ActionTools(env.Context).GetAction("Nope"));

        Assert.Contains("list_actions", ex.Message);
        Assert.DoesNotContain(env.Root, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Actions_are_not_available_when_the_server_is_off_and_answers_hold_no_path()
    {
        using var env = new McpTestEnvironment();
        WriteAction(env, "Review.md", "---\n_title: Review\n---\ntext");
        var listed = await new ActionTools(env.Context).ListActions();
        var read = await new ActionTools(env.Context).GetAction("Review");
        Assert.DoesNotContain(env.Root, listed + read, StringComparison.OrdinalIgnoreCase);

        env.WriteWorkspace(s => s.McpEnabled = false);

        await Assert.ThrowsAsync<McpException>(() => new ActionTools(env.Context).ListActions());
        await Assert.ThrowsAsync<McpException>(() => new ActionTools(env.Context).GetAction("Review"));
    }
}
