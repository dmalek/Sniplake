using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class McpRequestLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sniplake-reqlog-" + Guid.NewGuid().ToString("N"));

    private string LogPath => Path.Combine(_dir, McpRequestLog.FileName);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static McpRequestEntry Entry(string tool, string args = "", bool success = true, string message = "") =>
        new(DateTimeOffset.Now, tool, "Test", args, success, message);

    [Fact]
    public void Reads_the_newest_record_first()
    {
        McpRequestLog.Append(LogPath, Entry("search_items", "query=sql"));
        McpRequestLog.Append(LogPath, Entry("get_item", "path=SQL/a.md"));

        var entries = McpRequestLog.Read(LogPath);

        Assert.Equal(["get_item", "search_items"], entries.Select(e => e.Tool));
    }

    [Fact]
    public void A_line_break_in_a_value_cannot_fake_a_second_record()
    {
        McpRequestLog.Append(LogPath, Entry("search_items", "query=a\nb"));

        Assert.Single(McpRequestLog.Read(LogPath));
        Assert.Single(File.ReadAllLines(LogPath));
    }

    [Fact]
    public void Skips_damaged_lines_and_missing_files()
    {
        Assert.Empty(McpRequestLog.Read(LogPath));

        McpRequestLog.Append(LogPath, Entry("list_folders"));
        File.AppendAllText(LogPath, "not json" + Environment.NewLine);

        Assert.Single(McpRequestLog.Read(LogPath));
    }

    [Fact]
    public void Clear_removes_the_records()
    {
        McpRequestLog.Append(LogPath, Entry("list_folders"));

        McpRequestLog.Clear(LogPath);

        Assert.Empty(McpRequestLog.Read(LogPath));
    }
}
