using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Settings;

namespace Sniplake.Dialogs;

/// <summary>
/// The application settings, laid out like the Windows app: a list of sections on the left, the cards on the right. Closes with true
/// when the settings were saved, false when cancelled.
/// </summary>
public partial class SettingsWindow : Window
{
    private sealed record Section(Control Panel, string Title)
    {
        public override string ToString() => Title;
    }

    private List<Section> _sections = [];
    private bool _syncingSelection;

    public SettingsWindow() => InitializeComponent();

    public SettingsWindow(SettingsViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        _sections =
        [
            new(this.FindControl<Control>("SecGeneral")!, viewModel.SectionGeneral),
            new(this.FindControl<Control>("SecAppearance")!, viewModel.SectionAppearance),
            new(this.FindControl<Control>("SecMcp")!, viewModel.SectionMcp),
        ];
        var list = this.FindControl<ListBox>("SectionList")!;
        list.ItemsSource = _sections;
        list.SelectedIndex = 0;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private SettingsViewModel ViewModel => (SettingsViewModel)DataContext!;

    // A click on a section scrolls to it; scrolling marks the section that is at the top.

    private void SectionList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || ((ListBox)sender!).SelectedItem is not Section section)
        {
            return;
        }

        var scroll = this.FindControl<ScrollViewer>("SettingsScroll")!;
        scroll.UpdateLayout();
        var offset = section.Panel.TranslatePoint(new Point(0, 0), this.FindControl<Control>("SettingsPanel")!)?.Y ?? 0;
        scroll.Offset = new Vector(0, Math.Max(0, offset));
    }

    private void SettingsScroll_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.Y == 0 && e.ExtentDelta.Y == 0)
        {
            return;
        }

        var scroll = (ScrollViewer)sender!;
        var panel = this.FindControl<Control>("SettingsPanel")!;
        Section? current = null;
        foreach (var section in _sections)
        {
            if ((section.Panel.TranslatePoint(new Point(0, 0), panel)?.Y ?? 0) <= scroll.Offset.Y + 24)
            {
                current = section;
            }
        }

        var scrollable = scroll.Extent.Height - scroll.Viewport.Height;
        if (scrollable > 0 && scroll.Offset.Y >= scrollable - 1)
        {
            current = _sections.LastOrDefault();
        }

        var list = this.FindControl<ListBox>("SectionList")!;
        if (current is null || ReferenceEquals(current, list.SelectedItem))
        {
            return;
        }

        _syncingSelection = true;
        list.SelectedItem = current;
        _syncingSelection = false;
    }

    private async void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (await ViewModel.SaveAsync())
        {
            Close(true);
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
