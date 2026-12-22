using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class CreateFolderToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static McpTestEnvironment NewEnvironment(bool allowCreate = true)
    {
        var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpAllowCreate = allowCreate);
        return env;
    }

    [Fact]
    public async Task Creates_a_folder_with_its_parents()
    {
        using var env = NewEnvironment();

        var result = Parse(await new CreateFolderTools(env.Context).CreateFolder("SQL/Reports"));

        Assert.True(result.GetProperty("created").GetBoolean());
        Assert.Equal("SQL/Reports", result.GetProperty("folder").GetString());
        Assert.True(Directory.Exists(Path.Combine(env.ProjectFolder, "SQL", "Reports")));
    }

    [Fact]
    public async Task Folder_creation_is_refused_when_switched_off()
    {
        using var env = NewEnvironment(allowCreate: false);

        await Assert.ThrowsAsync<McpException>(() => new CreateFolderTools(env.Context).CreateFolder("SQL"));
        Assert.False(Directory.Exists(Path.Combine(env.ProjectFolder, "SQL")));
    }

    [Fact]
    public async Task An_existing_folder_is_refused()
    {
        using var env = NewEnvironment();
        Directory.CreateDirectory(Path.Combine(env.ProjectFolder, "SQL"));

        await Assert.ThrowsAsync<McpException>(() => new CreateFolderTools(env.Context).CreateFolder("sql"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../other/x")]
    [InlineData("..")]
    [InlineData("C:/Temp/x")]
    [InlineData("/abs")]
    [InlineData("_attachments")]
    [InlineData("a/_attachments")]
    [InlineData("bad:name")]
    public async Task Unsafe_folder_paths_are_refused(string path)
    {
        using var env = NewEnvironment();

        await Assert.ThrowsAsync<McpException>(() => new CreateFolderTools(env.Context).CreateFolder(path));
        Assert.False(Directory.Exists(Path.Combine(env.Root, "actions", "x")));
    }
}
