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

    [Fact]
    public void Instructions_DescribeTheNotesAndLimitThem()
    {
        var text = McpInstructions.Build("Default");

        Assert.Contains("> [!TOAI]", text);
        Assert.Contains("> [!FROMAI]", text);
        Assert.Contains("only when the user asks you to", text);
        Assert.Contains("remove the whole note", text);
        Assert.Contains("the only exception are the [!TOAI] notes", text);
    }
}
