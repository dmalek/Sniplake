using Sniplake.Core.Models;
using Sniplake.Core.Onboarding;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Onboarding;

/// <summary>
/// The example project of the first run: a few short documents of different types and statuses that explain Sniplake.
/// What it contains is in the Markdown files of <see cref="SampleProjectContent"/>, in the current language.
/// </summary>
public static class SampleProject
{
    /// <summary>
    /// Creates the project and returns its name, or null when nothing was created: the workspace already has a project
    /// (an old folder that was found again is never added to) or the folder could not be written.
    /// </summary>
    public static async Task<string?> CreateAsync(WorkspaceSession session, CancellationToken cancellationToken = default)
    {
        if (new ProjectCatalog(session.Paths).List().Count > 0)
        {
            return null;
        }

        var content = SampleProjectContent.Load();
        var project = content.Name;
        try
        {
            await session.ProjectFolders.CreateAsync(project, cancellationToken);
            var kinds = content.Documents.Select(d => d.Kind).Distinct().ToList();
            var info = new ProjectInfo(project, content.Description, Kinds: ProjectKinds.Arrange(null, kinds));
            await session.ProjectInfos.SetAsync(project, info, cancellationToken);
            await session.Kinds.ApplyAsync(project, info, cancellationToken);

            foreach (var sample in content.Documents)
            {
                var document = await session.ProjectDocumentService.CreateAsync(
                    project, sample.Title, template: null, sample.Body, cancellationToken, sample.Kind);
                if (document.RelativePath is not { } path)
                {
                    continue;
                }

                if (sample.HandOff is { } handOff)
                {
                    await session.ProjectDocumentService.HandOffAsync(path, handOff, cancellationToken);
                }
                else if (DocumentStatusField.Get(document) != sample.Status)
                {
                    await session.ProjectDocumentService.SetStatusAsync(path, sample.Status, cancellationToken);
                }
            }

            return project;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null; // the example is a courtesy; a problem with it must not stop the first start
        }
    }
}
