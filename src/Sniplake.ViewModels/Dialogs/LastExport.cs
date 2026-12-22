using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Dialogs;

/// <summary>The folder and format chosen last for an export, shared by the hand-off and export dialogs (kept only while the app runs).</summary>
internal static class LastExport
{
    public static string? Folder { get; set; }

    public static ExportFormat Format { get; set; } = ExportFormat.Markdown;

    public static Core.Markdown.MarkdownTheme Theme { get; set; }
}
