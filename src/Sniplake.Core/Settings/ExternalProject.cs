namespace Sniplake.Core.Settings;

/// <summary>
/// A project that lives outside the workspace: its folder is somewhere else on the computer, but it is used like any other project
/// of the workspace under <see cref="Name"/> (documents, MCP, search). Only the user adds or removes one, in Sniplake.
/// </summary>
public sealed class ExternalProject
{
    public ExternalProject()
    {
    }

    public ExternalProject(string name, string path, string dataFolder = "")
    {
        Name = name;
        Path = path;
        DataFolder = dataFolder;
    }

    /// <summary>The name of the project in the workspace: the first segment of the paths of its documents. Unique among all projects.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Full path of the project's folder.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Name of the folder in the workspace (<c>projects/.external/</c>) that keeps the project's <c>.sniplake-project.json</c>, history and recycle
    /// bin, so the project's own folder stays clean. Chosen once when the project is added and never changed. Empty: they are in <see cref="Path"/>.
    /// </summary>
    public string DataFolder { get; set; } = string.Empty;
}
