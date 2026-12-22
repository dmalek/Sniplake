using System.Text.Json;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class DocumentSignatureToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static McpTestEnvironment NewEnvironment()
    {
        var env = new McpTestEnvironment();
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = true;
            s.McpAllowEdit = true;
        });
        return env;
    }

    [Fact]
    public async Task A_document_created_through_mcp_is_signed_with_the_client_name()
    {
        using var env = NewEnvironment();
        env.Context.Author.SetClient("claude-code");

        Directory.CreateDirectory(Path.Combine(env.ProjectFolder, "SQL"));

        var created = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Upit", "SELECT 1", folder: "SQL"));
        var document = Parse(await new DocumentTools(env.Context).GetDocument(created.GetProperty("path").GetString()!));

        Assert.Equal("claude-code", document.GetProperty("createdBy").GetString());
        Assert.Equal("claude-code", document.GetProperty("updatedBy").GetString());
    }

    [Fact]
    public void A_client_without_a_name_is_still_marked_as_an_assistant()
    {
        var author = new McpAuthor();

        author.SetClient("  ");

        Assert.Equal(McpAuthor.UnknownClient, author.Name);
    }

    [Fact]
    public void The_profile_name_is_written_together_with_the_client_name()
    {
        var author = new McpAuthor();
        author.SetClient("claude-code");

        author.SetPerson(" Dalibor ");
        Assert.Equal("Dalibor (via claude-code)", author.Name);

        author.SetPerson("");
        Assert.Equal("claude-code", author.Name);
    }

    [Fact]
    public async Task A_document_saved_by_a_person_has_no_mcp_signature_on_it()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Moj", "tekst", "mcp");

        var read = Parse(await new DocumentTools(env.Context).GetDocument(document.RelativePath!));

        Assert.False(read.TryGetProperty("createdBy", out _)); // an unknown author is left out of the answer
        Assert.False(read.TryGetProperty("updatedBy", out _));
    }
}
