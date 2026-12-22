using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.Dialogs;
using Sniplake.Editor;
using Sniplake.ImportLog;
using Sniplake.McpLog;
using Sniplake.ViewModels;
using Sniplake.ViewModels.Layout;

namespace Sniplake;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = new SettingsService(AppDataLocation.ForCurrentPlatform().SettingsFilePath);
            // The language is needed before the first window exists; settings.json is a small file, so reading it here is fine.
            var saved = Task.Run(() => settings.LoadAsync()).GetAwaiter().GetResult();
            Loc.Initialize(saved.Language);
            ThemeApplier.Apply(saved.Theme);
            Sniplake.Preview.MarkdownPreview.DocumentTheme = saved.PreviewTheme;

            var loader = new WorkspaceLoader(settings, new RootFolderService(), AppDataLocation.DefaultWorkspaceFolder());
            var workspace = new WorkspaceContext(loader);
            var dialogs = new DialogService(() => desktop.MainWindow);
            var launcher = new ShellFileLauncher();
            var main = new MainViewModel(workspace, MainLayout.CreateDefaultPanes(workspace, dialogs, new EditorWindowService(workspace, dialogs, launcher), launcher, new McpLogWindowService(workspace, dialogs), new ImportLogWindowService(workspace, dialogs)));
            desktop.MainWindow = new MainWindow(settings, saved) { DataContext = main };
            _ = main.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
