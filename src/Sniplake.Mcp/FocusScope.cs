using ModelContextProtocol;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp;

/// <summary>
/// What inside the focused project the user narrowed the focus to in Sniplake: a folder (with its subfolders) or one document,
/// or one document. The assistant cannot
/// change it and gets nothing outside it. Paths are relative to the project, as in every tool answer, and compared without
/// regard to letter case.
/// </summary>
public sealed class FocusScope
{
    private FocusScope(string path, FocusKind kind)
    {
        Path = path;
        Kind = kind;
    }

    /// <summary>Path of the folder or document, relative to the project, using /.</summary>
    public string Path { get; }

    public FocusKind Kind { get; }

    /// <summary>True when the focus is narrowed to one document.</summary>
    public bool IsDocument => Kind == FocusKind.Document;

    /// <summary>Reads the settings: no scope or no known kind is no narrowing (null); a value the server may not serve is refused.</summary>
    /// <exception cref="McpException">The setting is not usable.</exception>
    public static FocusScope? Parse(string? setting, string? kindSetting)
    {
        if (string.IsNullOrWhiteSpace(setting) || !FocusKinds.TryParse(kindSetting, out var kind))
        {
            return null;
        }

        var normalized = McpPathGuard.NormalizeFolderPath(setting);
        if (normalized.Length == 0)
        {
            return null;
        }

        return new FocusScope(kind == FocusKind.Document ? McpPathGuard.NormalizeDocumentPath(setting) : normalized, kind);
    }

    /// <summary>Whether a document (path relative to the project) is inside the narrowed focus.</summary>
    public bool AllowsDocument(string relativePath)
    {
        var path = Clean(relativePath);
        return Kind switch
        {
            FocusKind.Document => Same(path, Path),
            _ => IsInside(path),
        };
    }

    /// <summary>
    /// Whether a folder (path relative to the project) is inside the narrowed focus: the folder itself or below it. A document as focus has no folders.
    /// </summary>
    public bool AllowsFolder(string relativePath)
    {
        var path = Clean(relativePath);
        return Kind switch
        {
            FocusKind.Document => false,
            _ => IsInside(path),
        };
    }

    /// <summary>Every path of a folder or document is refused the same way, whether it exists or not.</summary>
    public McpException Outside() =>
        new($"Not available: outside the narrowed focus ({Name}). Ask the user to change the focus in Sniplake if you need it.");

    /// <summary>A sentence for the assistant, added to what the server says about the focus.</summary>
    public string Describe() => Kind switch
    {
        FocusKind.Document =>
            $"The focus is narrowed to the single document '{Path}'; nothing else in the project can be read. New documents and folders can still be created elsewhere in the project. Only the user can change the focus (Sniplake, right-click in the tree).",
        _ =>
            $"The focus is narrowed to the folder '{Path}' of the project; reading is limited to it: everything outside it is unavailable and not listed, so something you do not find may exist elsewhere in the project. "
            + "New documents and folders can still be created elsewhere in the project (e.g. a specification next to the analyses), but do not create duplicates. Only the user can change the focus (Sniplake, right-click in the tree).",
    };

    /// <summary>The focus as the assistant is told about it in a refusal.</summary>
    private string Name => Path;

    private bool IsInside(string path) => Same(path, Path) || path.StartsWith(Path + "/", StringComparison.OrdinalIgnoreCase);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Clean(string path) => path.Replace('\\', '/').Trim('/');
}
