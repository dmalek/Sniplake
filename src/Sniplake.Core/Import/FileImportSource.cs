namespace Sniplake.Core.Import;

/// <summary>
/// A file on the computer, by absolute path. A link (symbolic link, junction) is followed to the real file before anything
/// is decided, so a link named <c>x.md</c> that leads to another kind of file is refused. Folders are not imported.
/// The file is only read.
/// </summary>
public sealed class FileImportSource : IImportSource
{
    private readonly string _path;
    private FileInfo? _resolved;

    public FileImportSource(string path)
    {
        _path = path ?? string.Empty;
    }

    public string Name => Path.GetFileName(_path.TrimEnd('\\', '/'));

    public string Origin => _path;

    public string Extension => Resolve().Extension;

    public long Length => Resolve().Length;

    public Stream Open()
    {
        var file = Resolve();
        try
        {
            return new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ImportException(ImportFailure.ReadFailed, $"The file '{Name}' could not be read.");
        }
    }

    private FileInfo Resolve()
    {
        if (_resolved is not null)
        {
            return _resolved;
        }

        if (string.IsNullOrWhiteSpace(_path) || !Path.IsPathFullyQualified(_path))
        {
            throw new ImportException(ImportFailure.NotAbsolutePath, "The path must be absolute (for example C:\\folder\\file.md).");
        }

        try
        {
            FileSystemInfo entry = Directory.Exists(_path) ? new DirectoryInfo(_path) : new FileInfo(_path);
            if (!entry.Exists)
            {
                throw new ImportException(ImportFailure.FileNotFound, $"The file '{Name}' does not exist.");
            }

            var target = entry.ResolveLinkTarget(returnFinalTarget: true) ?? entry;
            if (target is not FileInfo { Exists: true } file)
            {
                throw new ImportException(
                    target.Exists ? ImportFailure.NotAFile : ImportFailure.FileNotFound,
                    target.Exists ? $"'{Name}' is not a file; folders are not imported." : $"The file '{Name}' does not exist.");
            }

            _resolved = file;
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ImportException(ImportFailure.FileNotFound, $"The file '{Name}' could not be reached.");
        }
    }
}
