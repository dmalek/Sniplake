using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>
/// A plain folder of documents for tests of the generic document storage (repository, folders, templates). The product has only
/// the projects folder, so the generic tests use it.
/// </summary>
internal static class TestFolders
{
    public const string FolderName = RootFolderService.ProjectsFolder;

    public static FolderPathResolver Documents(RootFolderPaths paths) => FolderPathResolver.ForProjects(paths);

    public static string DocumentsPath(RootFolderPaths paths) => paths.Projects;
}
