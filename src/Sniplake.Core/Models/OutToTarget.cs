namespace Sniplake.Core.Models;

/// <summary>What a "where to" text of a hand-off points at, so the app can open it.</summary>
public enum OutToKind
{
    /// <summary>A web address (or an e-mail address): opened in the browser (the mail app).</summary>
    Web,

    /// <summary>A folder that exists: opened in the file manager.</summary>
    Folder,

    /// <summary>A file that exists: shown selected in the file manager.</summary>
    File,
}

/// <summary>Where an out document went, when that is something that can be opened: the kind and the address or full path.</summary>
public sealed record OutToTarget(OutToKind Kind, string Value)
{
    /// <summary>
    /// What the text points at: a web (http, https, mailto; "www." gets https) address, or an existing folder or file by its full path
    /// (environment variables are expanded). Anything else (a person, a ticket, a repository name) is plain text: null.
    /// </summary>
    public static OutToTarget? Resolve(string? text)
    {
        var trimmed = text?.Trim().Trim('"');
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
        {
            return new OutToTarget(OutToKind.Web, uri.AbsoluteUri);
        }

        string path;
        try
        {
            path = Environment.ExpandEnvironmentVariables(trimmed);
            if (!Path.IsPathRooted(path))
            {
                return null;
            }

            if (Directory.Exists(path))
            {
                return new OutToTarget(OutToKind.Folder, path);
            }

            return File.Exists(path) ? new OutToTarget(OutToKind.File, path) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null; // not a usable path
        }
    }
}
