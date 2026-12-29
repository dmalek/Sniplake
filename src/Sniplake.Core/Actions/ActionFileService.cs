using System.Text;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Actions;

/// <summary>An action file as the Actions page lists it: the path in <c>actions/</c> and the title it is shown under.</summary>
public sealed record ActionFile(string RelativePath, string Title);

public sealed record ActionFileList(IReadOnlyList<ActionFile> Actions, IReadOnlyList<DocumentLoadError> Errors);

/// <summary>
/// Manages the files of <c>actions/</c> as files: lists them, reads and saves their text, makes, renames and deletes them. Every
/// Markdown file there is an action; its text after the header is what the prompt carries (see <see cref="ActionCatalog"/>).
/// </summary>
public sealed class ActionFileService
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private readonly FolderPathResolver _resolver;
    private readonly DocumentRepository _repository;
    private readonly DocumentSerializer _serializer;

    public ActionFileService(RootFolderPaths paths, DocumentSerializer serializer)
    {
        _resolver = FolderPathResolver.ForActions(paths);
        _repository = new DocumentRepository(_resolver, serializer);
        _serializer = serializer;
    }

    /// <summary>The actions sorted by path; files that cannot be read are reported as errors.</summary>
    public async Task<ActionFileList> ListAsync(CancellationToken cancellationToken = default)
    {
        var result = await _repository.LoadAllAsync(cancellationToken);
        var actions = result.Documents
            .Where(d => d.Location is null && d.RelativePath is not null)
            .Select(d => new ActionFile(d.RelativePath!, d.Title))
            .OrderBy(a => a.RelativePath, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new ActionFileList(actions, result.Errors);
    }

    /// <summary>The raw text of an action file (header and body); null if the file does not exist.</summary>
    public async Task<string?> ReadTextAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var path = _resolver.ResolveFile(relativePath);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, useAsync: true);
        using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    /// <summary>Replaces the text of an existing action file. Any text is saved; use <see cref="Validate"/> to check it.</summary>
    public async Task SaveTextAsync(string relativePath, string text, CancellationToken cancellationToken = default)
    {
        var path = _resolver.ResolveFile(relativePath);
        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, text, Utf8NoBom, cancellationToken);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>A message describing why the text is not a usable action (invalid YAML header), or null if it is fine.</summary>
    public string? Validate(string text)
    {
        try
        {
            _serializer.ParseRaw(text);
            return null;
        }
        catch (DocumentFormatException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Makes a new, empty action with this title in <c>actions/</c> and returns its path.</summary>
    public async Task<string> CreateAsync(string title, CancellationToken cancellationToken = default)
    {
        var document = new Document { Title = title.Trim(), Content = string.Empty };
        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        return document.RelativePath!;
    }

    /// <summary>Writes a built-in action (see <see cref="DefaultActions"/>) to <c>actions/</c> as a new file and returns its path.</summary>
    public async Task<string> AddDefaultAsync(DefaultAction action, CancellationToken cancellationToken = default)
    {
        var document = new Document { Title = action.Title, Content = action.Instructions + "\n" };
        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        return document.RelativePath!;
    }

    /// <summary>Gives an action a new title; the file is renamed to match. Returns the new path.</summary>
    public async Task<string> RenameAsync(string relativePath, string newTitle, CancellationToken cancellationToken = default)
    {
        var document = await _repository.LoadAsync(relativePath, cancellationToken)
                       ?? throw new FileNotFoundException($"The action '{relativePath}' no longer exists.", relativePath);
        await _repository.RenameAsync(document, newTitle, cancellationToken);
        return document.RelativePath!;
    }

    public async Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var document = await _repository.LoadAsync(relativePath, cancellationToken);
        if (document is not null)
        {
            await _repository.DeleteAsync(document, cancellationToken);
        }
    }
}
