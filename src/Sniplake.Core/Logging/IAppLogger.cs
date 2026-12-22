namespace Sniplake.Core.Logging;

/// <summary>
/// Application log. Never pass document content to it: messages should contain only file paths,
/// operation names and exception types.
/// </summary>
public interface IAppLogger
{
    void Info(string message);

    void Warning(string message);

    /// <summary>
    /// Logs an error. Only the exception type and stack trace are written, not its message, because a message
    /// could in principle contain content.
    /// </summary>
    void Error(string message, Exception? exception = null);
}
