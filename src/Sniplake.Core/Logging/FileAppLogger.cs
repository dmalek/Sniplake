using System.Text;

namespace Sniplake.Core.Logging;

/// <summary>
/// Appends log lines to a text file. When the file grows past a size limit it is moved to <c>.1</c>
/// (replacing the previous one), so the log never grows without bound. Logging never throws.
/// </summary>
public sealed class FileAppLogger : IAppLogger
{
    public const long DefaultMaxBytes = 512 * 1024;

    private readonly string _filePath;
    private readonly long _maxBytes;
    private readonly TimeProvider _timeProvider;
    private readonly object _lock = new();

    public FileAppLogger(string filePath, long maxBytes = DefaultMaxBytes, TimeProvider? timeProvider = null)
    {
        _filePath = filePath;
        _maxBytes = maxBytes;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void Info(string message) => Write("INFO", message);

    public void Warning(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null)
    {
        var text = exception is null
            ? message
            : $"{message} ({exception.GetType().FullName}){Environment.NewLine}{exception.StackTrace}";
        Write("ERROR", text);
    }

    private void Write(string level, string text)
    {
        var timestamp = _timeProvider.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss.fff");
        var line = $"{timestamp} [{level}] {text}{Environment.NewLine}";

        lock (_lock)
        {
            try
            {
                var directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                RotateIfNeeded();
                File.AppendAllText(_filePath, line, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A log that cannot be written must not break the application.
            }
        }
    }

    private void RotateIfNeeded()
    {
        var info = new FileInfo(_filePath);
        if (info.Exists && info.Length >= _maxBytes)
        {
            File.Move(_filePath, _filePath + ".1", overwrite: true);
        }
    }
}
