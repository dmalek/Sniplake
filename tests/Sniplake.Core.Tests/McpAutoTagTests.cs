using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class McpAutoTagTests
{
    private static AppSettings Settings(bool enabled, bool edit, bool tagNew, string tag = "mcp")
    {
        var workspace = new Workspace("Default", Path.GetTempPath())
        {
            McpEnabled = enabled, McpAllowEdit = edit, McpTagNewDocuments = tagNew,
        };
        return new AppSettings { McpDocumentTag = tag, Workspaces = [workspace], ActiveWorkspace = "Default" };
    }

    [Fact]
    public void Gives_the_tag_when_everything_is_on()
    {
        var auto = new McpAutoTag();
        auto.Apply(Settings(true, true, true, " ai "));
        Assert.Equal("ai", auto.Tag);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void Gives_no_tag_when_a_switch_is_off(bool enabled, bool edit, bool tagNew)
    {
        var auto = new McpAutoTag();
        auto.Apply(Settings(enabled, edit, tagNew));
        Assert.Null(auto.Tag);
    }

    [Fact]
    public void Gives_no_tag_when_the_tag_is_not_usable()
    {
        var auto = new McpAutoTag();
        auto.Apply(Settings(true, true, true, "a,b"));
        Assert.Null(auto.Tag);
    }
}
