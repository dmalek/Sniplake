using Sniplake.Core.Logging;

namespace Sniplake.Core.Tests;

public sealed class FileAppLoggerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sniplake-log-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Writes_lines_with_level_and_creates_the_folder()
    {
        var path = Path.Combine(_dir, "logs", "app.log");
        var logger = new FileAppLogger(path);

        logger.Info("started");
        logger.Warning("careful");

        var text = File.ReadAllText(path);
        Assert.Contains("[INFO] started", text);
        Assert.Contains("[WARN] careful", text);
    }

    [Fact]
    public void Error_writes_exception_type_but_not_its_message()
    {
        var path = Path.Combine(_dir, "app.log");
        var logger = new FileAppLogger(path);

        Exception exception;
        try
        {
            throw new InvalidOperationException("secret document content");
        }
        catch (Exception ex)
        {
            exception = ex;
        }
        logger.Error("operation failed", exception);

        var text = File.ReadAllText(path);
        Assert.Contains("operation failed", text);
        Assert.Contains("System.InvalidOperationException", text);
        Assert.DoesNotContain("secret document content", text);
    }

    [Fact]
    public void Rotates_when_the_file_is_too_big()
    {
        var path = Path.Combine(_dir, "app.log");
        var logger = new FileAppLogger(path, maxBytes: 100);

        for (var i = 0; i < 20; i++)
        {
            logger.Info("line number " + i);
        }

        Assert.True(File.Exists(path + ".1"));
        Assert.True(new FileInfo(path).Length < 400);
    }

    [Fact]
    public void Does_not_throw_when_the_file_cannot_be_written()
    {
        Directory.CreateDirectory(_dir);
        var logger = new FileAppLogger(_dir); // a folder, not a file

        logger.Info("ignored");
    }
}
