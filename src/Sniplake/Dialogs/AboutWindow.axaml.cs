using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Sniplake.Core.Localization;

namespace Sniplake.Dialogs;

/// <summary>About: the logo, version, short description and the link to the website (as in the Windows app).</summary>
public partial class AboutWindow : Window
{
    private const string Website = "https://sniplake.com";

    public AboutWindow()
    {
        InitializeComponent();
        Title = Loc.T("about.title");
        this.FindControl<Image>("Logo")!.Source = new Bitmap(AssetLoader.Open(new Uri("avares://Sniplake/Assets/logo.png")));
        this.FindControl<TextBlock>("VersionText")!.Text = Loc.F("about.version", GetVersion());
        this.FindControl<TextBlock>("DescriptionText")!.Text = Loc.T("about.description");
        this.FindControl<Button>("OkButton")!.Content = Loc.T("common.ok");
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private static string GetVersion()
    {
        var info = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return info?.Split('+')[0] ?? "1.0.0"; // without the source revision suffix ("1.0.0+abc123")
    }

    private async void Link_Click(object? sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new Uri(Website));

    private void Ok_Click(object? sender, RoutedEventArgs e) => Close();
}
