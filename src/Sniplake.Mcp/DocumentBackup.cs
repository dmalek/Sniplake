using System.Security.Cryptography;
using System.Text;

namespace Sniplake.Mcp;

/// <summary>
/// Keeps a copy of a document as it was before the assistant replaced its text, so that a document the user wrote by hand
/// (and then tagged for the assistant) can always be got back. The copies live outside the workspace, next to the
/// settings, and hold the user's own documents only. The last few copies of each document are kept.
/// </summary>
public sealed class DocumentBackup
{
    public const int CopiesPerDocument = 10;

    private readonly string _folder;

    public DocumentBackup(string folder)
    {
        _folder = folder;
    }

    /// <summary>Copies the file of the document; fails (and then nothing may be changed) if the copy cannot be made.</summary>
    /// <exception cref="IOException">The copy could not be made.</exception>
    public void Save(string workspaceId, string relativePath, string documentFile)
    {
        var directory = Path.Combine(_folder, Slug(workspaceId), Slug(relativePath) + "-" + Hash(relativePath));
        Directory.CreateDirectory(directory);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
        var target = Path.Combine(directory, stamp + ".md");
        for (var n = 2; File.Exists(target); n++)
        {
            target = Path.Combine(directory, $"{stamp}-{n}.md");
        }
        File.Copy(documentFile, target);

        // Names start with the time, so the oldest copies sort first.
        foreach (var old in Directory.GetFiles(directory, "*.md").Order(StringComparer.Ordinal).SkipLast(CopiesPerDocument))
        {
            File.Delete(old);
        }
    }

    private static string Slug(string text)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = text.Select(c => c == '/' || c == '\\' || Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray();
        var slug = new string(chars).Trim(' ', '.');
        return slug.Length == 0 ? "_" : slug.Length > 80 ? slug[..80] : slug;
    }

    // Keeps "a/b.md" and "a_b.md" apart although their readable names are the same.
    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToLowerInvariant())))[..8].ToLowerInvariant();
}
