using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Sniplake.Core.Models;

namespace Sniplake.Core.Sharing;

/// <summary>
/// The links of shared documents, kept in a JSON file next to settings.json (never in the root folder). Only the user
/// creates or revokes links; the MCP server has no access to this class.
/// </summary>
public sealed class ShareLinkStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private readonly List<ShareLink> _links = [];
    private ITimer? _expiryTimer;

    public ShareLinkStore(string path, TimeProvider? time = null)
    {
        _path = path;
        _time = time ?? TimeProvider.System;
        Load();
        lock (_lock)
        {
            ScheduleExpiry();
        }
    }

    /// <summary>Raised (possibly on another thread) after links were added, removed or opened.</summary>
    public event EventHandler? Changed;

    /// <summary>The links that still work, newest first.</summary>
    public IReadOnlyList<ShareLink> Links
    {
        get
        {
            lock (_lock)
            {
                var now = _time.GetUtcNow().UtcDateTime;
                return _links.Where(l => !l.IsExpired(now)).OrderByDescending(l => l.CreatedUtc).Select(Copy).ToList();
            }
        }
    }

    /// <summary>Number of links that still work; the server listens only while this is above zero.</summary>
    public int ActiveCount
    {
        get
        {
            lock (_lock)
            {
                var now = _time.GetUtcNow().UtcDateTime;
                return _links.Count(l => !l.IsExpired(now));
            }
        }
    }

    /// <summary>The working link with this token, or null (unknown, revoked or expired: callers must not tell them apart).</summary>
    public ShareLink? FindActive(string token)
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            return _links.Where(l => !l.IsExpired(now)).Where(l => TokensEqual(l.Token, token)).Select(Copy).FirstOrDefault();
        }
    }

    /// <summary>The working link of a document, or null when it is not shared.</summary>
    public ShareLink? FindForDocument(string workspace, string documentPath)
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            return _links
                .Where(l => !l.IsExpired(now) && SameDocument(l, workspace, documentPath))
                .Select(Copy).FirstOrDefault();
        }
    }

    /// <summary>Shares the document; an already shared document gets its existing link back (with the expiry unchanged).</summary>
    /// <param name="token">A token made earlier with <see cref="NewToken"/> (so the link could be shown before sharing); a new one if null.</param>
    public ShareLink Share(string workspace, string documentPath, string title, TimeSpan? lifetime, string? token = null)
    {
        ShareLink result;
        lock (_lock)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var existing = _links.FirstOrDefault(l => !l.IsExpired(now) && SameDocument(l, workspace, documentPath));
            if (existing is not null)
            {
                return Copy(existing);
            }

            result = new ShareLink
            {
                Token = token is { Length: >= 32 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? token : NewToken(),
                Workspace = workspace,
                DocumentPath = documentPath,
                Title = title,
                CreatedUtc = now,
                ExpiresUtc = lifetime is { } span ? now + span : null,
            };
            _links.Add(result);
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return Copy(result);
    }

    /// <summary>A new random token for a link (24 random bytes, base64url).</summary>
    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(24));

    /// <summary>Documents that the page was opened; also keeps the title in the list current.</summary>
    public void MarkOpened(string token, string title)
    {
        lock (_lock)
        {
            var link = _links.FirstOrDefault(l => TokensEqual(l.Token, token));
            if (link is null)
            {
                return;
            }

            link.LastOpenedUtc = _time.GetUtcNow().UtcDateTime;
            link.Title = title;
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changes how long the link works, counted from now (null: no expiry). False when the link does not work (any more).</summary>
    public bool SetExpiry(string token, TimeSpan? lifetime)
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var link = _links.FirstOrDefault(l => !l.IsExpired(now) && TokensEqual(l.Token, token));
            if (link is null)
            {
                return false;
            }

            link.ExpiresUtc = lifetime is { } span ? now + span : null;
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Revoke(string token) => RemoveWhere(l => TokensEqual(l.Token, token)) > 0;

    public int RevokeForDocument(string workspace, string documentPath) =>
        RemoveWhere(l => SameDocument(l, workspace, documentPath));

    /// <summary>Revokes the links of all documents in a folder and its subfolders (empty path: the whole workspace).</summary>
    public int RevokeUnderFolder(string workspace, string folderPath) =>
        RemoveWhere(l => l.Workspace.Equals(workspace, StringComparison.OrdinalIgnoreCase) && (folderPath.Length == 0
                             || l.DocumentPath.StartsWith(folderPath.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)));

    public void RevokeAll() => RemoveWhere(_ => true);

    private int RemoveWhere(Predicate<ShareLink> match)
    {
        int removed;
        lock (_lock)
        {
            removed = _links.RemoveAll(match);
            if (removed > 0)
            {
                Save();
            }
        }

        if (removed > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return removed;
    }

    private static bool SameDocument(ShareLink link, string workspace, string documentPath) =>
        link.Workspace.Equals(workspace, StringComparison.OrdinalIgnoreCase)
        && link.DocumentPath.Equals(documentPath, StringComparison.OrdinalIgnoreCase);

    private static bool TokensEqual(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a), System.Text.Encoding.UTF8.GetBytes(b));

    private static ShareLink Copy(ShareLink l) => new()
    {
        Token = l.Token, Workspace = l.Workspace, DocumentPath = l.DocumentPath, Title = l.Title,
        CreatedUtc = l.CreatedUtc, ExpiresUtc = l.ExpiresUtc, LastOpenedUtc = l.LastOpenedUtc,
    };

    private void Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<List<ShareLink>>(File.ReadAllText(_path)) is { } loaded)
            {
                var now = _time.GetUtcNow().UtcDateTime;
                _links.AddRange(loaded.Where(l => l.Token.Length >= 20 && !l.IsExpired(now)));
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // An unreadable file means no links: nothing is shared rather than something unintended.
        }
    }

    /// <summary>Arms one timer for the nearest expiry so <see cref="Changed"/> is raised when a link stops working. Call under the lock.</summary>
    private void ScheduleExpiry()
    {
        _expiryTimer?.Dispose();
        _expiryTimer = null;
        var now = _time.GetUtcNow().UtcDateTime;
        var next = _links.Where(l => !l.IsExpired(now) && l.ExpiresUtc is not null).Min(l => l.ExpiresUtc);
        if (next is null)
        {
            return;
        }

        // Timers cannot wait longer than about 49 days; a longer wait just fires early and re-arms.
        var due = TimeSpan.FromMilliseconds(Math.Min((next.Value - now).TotalMilliseconds + 50, 4_000_000_000));
        _expiryTimer = _time.CreateTimer(_ =>
        {
            lock (_lock)
            {
                ScheduleExpiry();
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }, null, due, Timeout.InfiniteTimeSpan);
    }

    private void Save()
    {
        ScheduleExpiry();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_links, JsonOptions));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The links keep working in memory; they are only lost on restart.
        }
    }
}
