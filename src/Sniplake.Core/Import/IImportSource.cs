namespace Sniplake.Core.Import;

/// <summary>
/// Where the text of one import comes from. Phase 1 has only <see cref="FileImportSource"/>; an address (<c>UrlImportSource</c>)
/// can be added later without touching the pipeline. Members that look at the source throw <see cref="ImportException"/>.
/// </summary>
public interface IImportSource
{
    /// <summary>Short name shown in the result (the file name).</summary>
    string Name { get; }

    /// <summary>Where it came from, for the import log only (the full path).</summary>
    string Origin { get; }

    /// <summary>Extension of the real file or document, with the dot (<c>.md</c>); decides the converter.</summary>
    string Extension { get; }

    /// <summary>Size in bytes.</summary>
    long Length { get; }

    Stream Open();
}
