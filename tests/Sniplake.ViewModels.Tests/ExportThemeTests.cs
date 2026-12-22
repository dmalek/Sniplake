using Sniplake.Core.Markdown;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.Tests;

public sealed class ExportThemeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sniplake-exporttheme-" + Guid.NewGuid().ToString("N"));

    public ExportThemeTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public async Task The_look_is_offered_and_exported_only_for_html()
    {
        var dialog = new ExportViewModel(null!) { Folder = _folder };
        dialog.SelectedTheme = dialog.Themes.Single(choice => choice.Value == MarkdownTheme.Docs);

        dialog.SelectedFormat = dialog.Formats.Single(choice => choice.Format == ExportFormat.Markdown);
        Assert.False(dialog.ShowTheme);
        Assert.Equal(MarkdownTheme.Default, (await dialog.BuildAsync())!.Theme);

        dialog.SelectedFormat = dialog.Formats.Single(choice => choice.Format == ExportFormat.Html);
        Assert.True(dialog.ShowTheme);
        Assert.Equal(MarkdownTheme.Docs, (await dialog.BuildAsync())!.Theme);
    }

    [Fact]
    public async Task An_html_file_has_the_chosen_look()
    {
        var path = await new DocumentExporter().ExportAsync("Plan", "> quote", new ExportTarget(ExportFormat.Html, _folder, MarkdownTheme.Docs));

        Assert.Contains("#eef4ff", File.ReadAllText(path));
    }
}
