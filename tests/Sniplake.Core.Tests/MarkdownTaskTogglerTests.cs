using Sniplake.Core.Markdown;
using Xunit;

namespace Sniplake.Core.Tests;

public class MarkdownTaskTogglerTests
{
    [Fact]
    public void Toggle_checks_and_unchecks_the_requested_checkbox_only()
    {
        const string text = "# List\n- [ ] one\n- [x] two\n- [ ] three\n";

        Assert.Equal("# List\n- [ ] one\n- [x] two\n- [x] three\n", MarkdownTaskToggler.Toggle(text, 2));
        Assert.Equal("# List\n- [ ] one\n- [ ] two\n- [ ] three\n", MarkdownTaskToggler.Toggle(text, 1));
    }

    [Fact]
    public void Toggle_ignores_checkboxes_in_code_blocks()
    {
        const string text = "```\n- [ ] code\n```\n- [ ] real\n";

        Assert.Equal("```\n- [ ] code\n```\n- [x] real\n", MarkdownTaskToggler.Toggle(text, 0));
    }

    [Fact]
    public void Toggle_handles_nested_and_crlf_text()
    {
        const string text = "- [ ] a\r\n  - [ ] b\r\n";

        Assert.Equal("- [ ] a\r\n  - [x] b\r\n", MarkdownTaskToggler.Toggle(text, 1));
    }

    [Fact]
    public void Toggle_returns_null_for_missing_checkbox()
    {
        Assert.Null(MarkdownTaskToggler.Toggle("- [ ] a", 1));
        Assert.Null(MarkdownTaskToggler.Toggle("- [ ] a", -1));
    }
}
