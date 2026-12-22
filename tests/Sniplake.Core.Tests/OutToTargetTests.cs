using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public sealed class OutToTargetTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-outto-" + Guid.NewGuid().ToString("N"));

    public OutToTargetTests() => Directory.CreateDirectory(_temp);

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Theory]
    [InlineData("https://example.com/page", "https://example.com/page")]
    [InlineData("  \"http://example.com\"  ", "http://example.com/")]
    [InlineData("www.example.com", "https://www.example.com/")]
    [InlineData("mailto:ana@example.com", "mailto:ana@example.com")]
    public void A_web_or_mail_address_is_opened_in_the_browser(string text, string expected)
    {
        Assert.Equal(new OutToTarget(OutToKind.Web, expected), OutToTarget.Resolve(text));
    }

    [Fact]
    public void An_existing_folder_or_file_is_opened_by_its_full_path()
    {
        var file = Path.Combine(_temp, "spec.docx");
        File.WriteAllText(file, "x");

        Assert.Equal(new OutToTarget(OutToKind.Folder, _temp), OutToTarget.Resolve(_temp));
        Assert.Equal(new OutToTarget(OutToKind.File, file), OutToTarget.Resolve($"\"{file}\""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ana Horvat")]
    [InlineData("PROJ-123")]
    [InlineData("ftp://example.com")]
    [InlineData("relative/folder")]
    public void Anything_else_is_plain_text(string? text)
    {
        Assert.Null(OutToTarget.Resolve(text));
    }

    [Fact]
    public void A_path_that_does_not_exist_is_plain_text()
    {
        Assert.Null(OutToTarget.Resolve(Path.Combine(_temp, "missing")));
    }
}
