using System.Text.Json;

namespace Sniplake.Core.Settings;

/// <summary>One request an AI assistant made to the MCP server. Never carries document text, only what was asked for.</summary>
/// <param name="Time">When the call arrived.</param>
/// <param name="Tool">Name of the tool, e.g. <c>search_documents</c>.</param>
/// <param name="Workspace">Name of the workspace that answered.</param>
/// <param name="Arguments">The arguments as short text; long values (document text) are replaced by their length.</param>
/// <param name="Success">Whether the assistant got an answer rather than an error or a refusal.</param>
/// <param name="Message">Why it failed (the text the assistant saw); empty on success.</param>
/// <param name="Client">The application that called, as it introduced itself (name and version); empty when unknown or in older records.</param>
/// <param name="Action">What the request did as a key (<c>search_documents</c>), turned into a sentence by <see cref="McpActionDescription"/>; empty in older records.</param>
/// <param name="Subject">What the action was about (search words, title, path); empty when there is none.</param>
public sealed record McpRequestEntry(DateTimeOffset Time, string Tool, string Workspace, string Arguments, bool Success, string Message, string Client = "", string Action = "", string Subject = "");

/// <summary>
/// The record of requests, one JSON object per line in <c>mcp-requests.log</c> next to settings.json. The MCP server appends
/// to it and Sniplake shows it, so both agree on the format here. A record that cannot be written never fails the request.
/// </summary>
public static class McpRequestLog
{
    public const string FileName = "mcp-requests.log";
    private const long MaxBytes = 1_000_000;
    private static readonly object Lock = new();

    public static string PathFor(string settingsPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, FileName);

    public static void Append(string path, McpRequestEntry entry)
    {
        // One object per line; JSON escapes line breaks, so a value cannot fake a second record.
        var line = JsonSerializer.Serialize(entry);
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Move(path, path + ".1", overwrite: true);
                }
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(stream);
                writer.WriteLine(line);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The request is answered either way.
        }
    }

    /// <summary>The newest records first (at most <paramref name="max"/>); empty when there is no file or it cannot be read.</summary>
    public static IReadOnlyList<McpRequestEntry> Read(string path, int max = 500)
    {
        var entries = new List<McpRequestEntry>();
        try
        {
            if (!File.Exists(path))
            {
                return entries;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                try
                {
                    if (JsonSerializer.Deserialize<McpRequestEntry>(line) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // A damaged line is skipped.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Show what was read so far.
        }

        entries.Reverse();
        return entries.Count > max ? entries.GetRange(0, max) : entries;
    }

    public static void Clear(string path)
    {
        try
        {
            lock (Lock)
            {
                File.Delete(path);
                File.Delete(path + ".1");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left as it is; the window shows it again.
        }
    }
}
