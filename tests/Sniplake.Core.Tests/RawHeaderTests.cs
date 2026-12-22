using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class RawHeaderTests
{
    [Theory]
    [InlineData("---\n_name: A\n---\n\n## Title\ntext", "---\n_name: A\n---\n\n", "## Title\ntext")]
    [InlineData("---\r\n_name: A\r\n---\r\n\r\nbody", "---\r\n_name: A\r\n---\r\n\r\n", "body")]
    [InlineData("---\n_name: A\n---\nbody", "---\n_name: A\n---\n", "body")]
    [InlineData("---\n_name: A\n---\n\n\nbody", "---\n_name: A\n---\n\n", "\nbody")]
    [InlineData("---\n_name: A\n---", "---\n_name: A\n---", "")]
    [InlineData("\uFEFF---\n_name: A\n---\n\nbody", "\uFEFF---\n_name: A\n---\n\n", "body")]
    [InlineData("no header", "", "no header")]
    [InlineData("---\nnever closed", "", "---\nnever closed")]
    [InlineData("", "", "")]
    public void The_header_and_the_body_are_split_without_changing_a_character(string text, string header, string body)
    {
        var (actualHeader, actualBody) = RawHeader.Split(text);

        Assert.Equal(header, actualHeader);
        Assert.Equal(body, actualBody);
        Assert.Equal(text, actualHeader + actualBody);
    }
}
