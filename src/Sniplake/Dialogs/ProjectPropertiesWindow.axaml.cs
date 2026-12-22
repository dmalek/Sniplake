using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.Dialogs;

/// <summary>
/// The project properties (and the properties of a project being created), laid out like the Windows app: a list of sections on
/// the left, the cards on the right. Closes with the entered properties, or null when cancelled; nothing is saved here.
/// </summary>
public partial class ProjectPropertiesWindow : Window
{
    private sealed record Section(Control Panel, string Title)
    {
        public override string ToString() => Title;
    }

    private List<Section> _sections = [];
    private bool _syncingSelection;

    public ProjectPropertiesWindow() => InitializeComponent();

    public ProjectPropertiesWindow(ProjectPropertiesViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        _sections =
        [
            new(this.FindControl<Control>("SecGeneral")!, viewModel.SectionGeneral),
            new(this.FindControl<Control>("SecKinds")!, viewModel.KindsTitle),
            new(this.FindControl<Control>("SecStatuses")!, viewModel.StatusesTitle),
            new(this.FindControl<Control>("SecSafety")!, viewModel.SafetyTitle),
        ];
        var list = this.FindControl<ListBox>("SectionList")!;
        list.ItemsSource = _sections;
        list.SelectedIndex = 0;
        Opened += (_, _) =>
        {
            var name = this.FindControl<TextBox>("NameBox")!;
            name.Focus();
            name.SelectAll();
        };
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private ProjectPropertiesViewModel ViewModel => (ProjectPropertiesViewModel)DataContext!;

    // A click on a section scrolls to it; scrolling marks the section that is at the top.

    private void SectionList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || ((ListBox)sender!).SelectedItem is not Section section)
        {
            return;
        }

        var scroll = this.FindControl<ScrollViewer>("PropertiesScroll")!;
        scroll.UpdateLayout();
        var offset = section.Panel.TranslatePoint(new Point(0, 0), this.FindControl<Control>("PropertiesPanel")!)?.Y ?? 0;
        scroll.Offset = new Vector(0, Math.Max(0, offset));
    }

    private void PropertiesScroll_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.Y == 0 && e.ExtentDelta.Y == 0)
        {
            return;
        }

        var scroll = (ScrollViewer)sender!;
        var panel = this.FindControl<Control>("PropertiesPanel")!;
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

    /// <summary>Opens the catalog of all the document types to tick the ones the project uses.</summary>
    private async void PickKinds_Click(object? sender, RoutedEventArgs e)
    {
        var chosen = await new KindPickerWindow(ViewModel).ShowDialog<IReadOnlyList<DocumentKind>?>(this);
        if (chosen is { Count: > 0 })
        {
            ViewModel.SetEnabledKinds(chosen);
        }
    }

    /// <summary>The gear of a type: its description, icon and colour in a dialog of their own.</summary>
    private async void KindProperties_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: KindRowViewModel row })
        {
            return;
        }

        var edit = await new KindPropertiesWindow(ViewModel.CreateKindProperties(row)).ShowDialog<KindAppearanceEdit?>(this);
        if (edit is not null)
        {
            ViewModel.ApplyKindEdit(row, edit);
        }
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanAccept)
        {
            Close(ViewModel.Build());
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
