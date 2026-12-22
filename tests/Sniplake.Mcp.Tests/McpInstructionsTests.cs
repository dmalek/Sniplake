using Xunit;

namespace Sniplake.Mcp.Tests;

public class McpInstructionsTests
{
    [Fact]
    public void Instructions_TellAgentToUseMermaid()
    {
        var text = McpInstructions.Build("Default");

        Assert.Contains("```mermaid", text);
    }
}
