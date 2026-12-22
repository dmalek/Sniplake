namespace Sniplake.Core.Logging;

/// <summary>Logger that discards everything; the default when no logger is supplied.</summary>
public sealed class NullAppLogger : IAppLogger
{
    public static NullAppLogger Instance { get; } = new();

    public void Info(string message)
    {
    }

    public void Warning(string message)
    {
    }

    public void Error(string message, Exception? exception = null)
    {
    }
}
