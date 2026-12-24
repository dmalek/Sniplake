using Avalonia;
using Avalonia.Controls;
using Sniplake.Core.Settings;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Sniplake;

public partial class MainWindow : Window
{
    private readonly ISettingsService? _settings;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _tracking;
    private PixelPoint _normalPosition;
    private Size _normalSize;

    public MainWindow() => InitializeComponent();

    public MainWindow(ISettingsService settings, AppSettings saved) : this()
    {
        _settings = settings;
        if (saved.WindowWidth >= MinWidth && saved.WindowHeight >= MinHeight)
        {
            Width = saved.WindowWidth;
            Height = saved.WindowHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(saved.WindowX, saved.WindowY);
        }

        if (saved.WindowMaximized)
            WindowState = WindowState.Maximized;

        PositionChanged += OnPositionChanged;
        PaneArea.SetSavedWidths(saved.PaneWidths);
        PaneArea.WidthsChanged += widths => Save(s => s.PaneWidths = new Dictionary<string, double>(widths));
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveWindowState();
        };
        Opened += (_, _) =>
        {
            KeepOnScreen();
            _normalPosition = Position;
            _normalSize = new Size(Width, Height);
            _tracking = true;
        };
    }

    // A saved position on a screen that is gone (another monitor, another resolution) must not leave the window out of reach.
    private void KeepOnScreen()
    {
        if (WindowState != WindowState.Normal)
            return;
        var frame = new PixelRect(Position, PixelSize.FromSize(Bounds.Size, DesktopScaling));
        if (Screens.All.Any(screen => screen.WorkingArea.Intersects(frame) && screen.WorkingArea.Intersect(frame).Width >= 100 && screen.WorkingArea.Intersect(frame).Height >= 50))
            return;
        if (Screens.Primary is { } primary)
            Position = new PixelPoint(primary.WorkingArea.X + 50, primary.WorkingArea.Y + 50);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (!_tracking || _settings is null || WindowState == WindowState.Minimized)
            return;

        if (change.Property == WindowStateProperty)
        {
            var maximized = WindowState == WindowState.Maximized;
            Save(s => s.WindowMaximized = maximized);
        }
        else if (WindowState == WindowState.Normal && (change.Property == WidthProperty || change.Property == HeightProperty || change.Property == BoundsProperty))
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    private void OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_tracking && WindowState == WindowState.Normal)
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    // Position and size of the normal (not maximized) window, kept after a short pause in moving or resizing it.
    private void SaveWindowState()
    {
        if (WindowState != WindowState.Normal)
            return;
        var position = Position;
        var size = Bounds.Size;
        if (size.Width < MinWidth || size.Height < MinHeight)
            return;
        Save(s =>
        {
            s.WindowX = position.X;
            s.WindowY = position.Y;
            s.WindowWidth = size.Width;
            s.WindowHeight = size.Height;
        });
    }

    private async void Save(Action<AppSettings> change)
    {
        try
        {
            var settings = await _settings!.LoadAsync();
            change(settings);
            await _settings.SaveAsync(settings);
        }
        catch (Exception)
        {
            // Not being able to remember the window is not worth bothering the user.
        }
    }

    private async void OnAboutClick(object? sender, RoutedEventArgs e) => await new Dialogs.AboutWindow().ShowDialog(this);

    private async void OnAiConfigClick(object? sender, RoutedEventArgs e) => await new Dialogs.AiConfigWindow().ShowDialog(this);

    private async void OnMcpCleanupClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainViewModel main)
        {
            await new Dialogs.McpCleanupWindow(main.CreateMcpCleanup(new Dialogs.DialogService(() => this))).ShowDialog(this);
        }
    }

    private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

    // A choice in the focus menu closes it.
    // (after the click has run its command: closing at once would detach the button before the command is executed)
    private void OnFocusMenuClick(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => FocusButton.Flyout?.Hide(), DispatcherPriority.Background);
}
