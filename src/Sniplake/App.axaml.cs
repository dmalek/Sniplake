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
using Sniplake.ViewModels.Onboarding;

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

            void StartMain()
            {
                var dialogs = new DialogService(() => desktop.MainWindow);
                var launcher = new ShellFileLauncher();
                var main = new MainViewModel(workspace, MainLayout.CreateDefaultPanes(workspace, dialogs, new EditorWindowService(workspace, dialogs, launcher), launcher, new McpLogWindowService(workspace, dialogs), new ImportLogWindowService(workspace, dialogs)));
                var window = new MainWindow(settings, saved) { DataContext = main };
                desktop.MainWindow = window;
                window.Show();
                _ = main.InitializeAsync();
            }

            if (saved.Workspaces.Count == 0 && saved.RootFolder is null)
            {
                // The very first run: a welcome dialog before the main window. Closing or skipping it is fine; the defaults apply.
                WelcomeWindow? welcome = null;
                var welcomeModel = new WelcomeViewModel(
                    saved, AiConfigWindow.FindServerPath(), AppDataLocation.DefaultWorkspaceFolder(), new DialogService(() => welcome), ThemeApplier.Apply);
                welcome = new WelcomeWindow(welcomeModel);
                var started = false;
                welcome.Closing += (_, _) =>
                {
                    if (started)
                    {
                        return;
                    }

                    started = true;
                    welcomeModel.Apply(saved);
                    Task.Run(() => settings.SaveAsync(saved)).GetAwaiter().GetResult();
                    loader.CreateSampleProject = welcomeModel.WantsSampleProject;
                    StartMain(); // the main window is shown before the dialog closes, so the application does not end in between
                };
                desktop.MainWindow = welcome;
            }
            else
            {
                StartMain();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
