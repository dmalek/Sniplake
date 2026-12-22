using ModelContextProtocol;
using Sniplake.Mcp;

namespace Sniplake.Mcp.Tests;

public class McpPathGuardTests
{
    [Theory]
    [InlineData("duplikati.md", "duplikati.md")]
    [InlineData("SQL/MSSQL/duplikati.md", "SQL/MSSQL/duplikati.md")]
    [InlineData("SQL\\MSSQL\\duplikati.md", "SQL/MSSQL/duplikati.md")]
    [InlineData("SQL//duplikati.MD", "SQL/duplikati.MD")]
    public void Accepts_plain_document_paths(string input, string expected) =>
        Assert.Equal(expected, McpPathGuard.NormalizeDocumentPath(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("other/Posao/a3f9c2e1.bin")]
    [InlineData("../other/Posao/a3f9c2e1.bin")]
    [InlineData("../other/x.md")]
    [InlineData("SQL/../../other/x.md")]
    [InlineData("SQL/./x.md")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("C:/Users/x/notes/a.md")]
    [InlineData("/etc/passwd")]
    [InlineData("\\\\server\\share\\a.md")]
    [InlineData("\\other\\x.md")]
    [InlineData("note.md:secret")]
    [InlineData("_attachments/image.md")]
    [InlineData("SQL/_ATTACHMENTS/a.md")]
    [InlineData("SQL/x.md.")]
    [InlineData("SQL /x.md")]
    [InlineData("notes.txt")]
    [InlineData("SQL/folder")]
    [InlineData("a*b.md")]
    [InlineData(".history/3f2a.md")]
    [InlineData("Projekt/.history/3f2a.md")]
    [InlineData("Projekt/.recycle-bin/3f2a.md")]
    [InlineData(".hidden.md")]
    public void Rejects_everything_else(string? input) =>
        Assert.Throws<McpException>(() => McpPathGuard.NormalizeDocumentPath(input));

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("SQL/MSSQL", "SQL/MSSQL")]
    [InlineData("SQL\\MSSQL\\", "SQL/MSSQL")]
    public void Accepts_folder_paths(string? input, string expected) =>
        Assert.Equal(expected, McpPathGuard.NormalizeFolderPath(input));

    [Theory]
    [InlineData("..")]
    [InlineData("../other")]
    [InlineData("C:\\")]
    [InlineData("/")]
    [InlineData("_attachments")]
    [InlineData("SQL/_attachments")]
    [InlineData(".history")]
    [InlineData("Projekt/.recycle-bin")]
    public void Rejects_unsafe_folder_paths(string input) =>
        Assert.Throws<McpException>(() => McpPathGuard.NormalizeFolderPath(input));

    [Fact]
    public void Finds_a_symbolic_link_anywhere_on_the_path()
    {
        using var env = new McpTestEnvironment();
        var outside = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "a.md"), "x");

        var link = Path.Combine(env.ProjectFolder, "link");
        try
        {
            Directory.CreateSymbolicLink(link, outside);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return; // creating symbolic links needs a privilege this machine does not give; nothing to check
        }

        var documentsRoot = env.ProjectFolder;
        Assert.True(McpPathGuard.HasReparsePoint(documentsRoot, "link/a.md"));
        Assert.True(McpPathGuard.HasReparsePoint(documentsRoot, "link"));
        Assert.False(McpPathGuard.HasReparsePoint(documentsRoot, "other/a.md"));
    }
}
