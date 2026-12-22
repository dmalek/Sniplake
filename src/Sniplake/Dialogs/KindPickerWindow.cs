using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Sniplake.Converters;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.Dialogs;

/// <summary>
/// Chooses which document types a project uses out of the whole catalog, like the Windows app: the activities (plus "In the
/// project" and "All") on the left filter the types on the right, one row per type with a check box. At least one type stays
/// ticked. Closes with the ticked types, or null when cancelled; nothing is turned on or off here.
/// </summary>
public sealed class KindPickerWindow : Window
{
    /// <summary>An entry of the filter: the types already in the project, all the types, or the types of one activity.</summary>
    private sealed record FilterEntry(string LabelKey, ProjectProfile? Profile, bool InProject = false)
    {
        public override string ToString() => Loc.T(LabelKey);
    }

    private readonly Dictionary<DocumentKind, CheckBox> _boxes = [];
    private readonly Dictionary<DocumentKind, Border> _cards = [];
    private readonly IReadOnlySet<DocumentKind> _inProject;
    private readonly Button _ok;

    public KindPickerWindow(ProjectPropertiesViewModel viewModel)
    {
        Title = Loc.T("kindPicker.title");
        Width = 860;
        Height = 640;
        MinWidth = 680;
        MinHeight = 420;
        CanMinimize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        _inProject = viewModel.AllKinds.Where(kind => kind.IsEnabled).Select(kind => kind.Kind).ToHashSet();

        var rows = new StackPanel { Spacing = 4 };
        foreach (var kind in viewModel.AllKinds)
        {
            var card = BuildCard(kind);
            _cards[kind.Kind] = card;
            rows.Children.Add(card);
        }

        // Left: the activities (plus "In the project" and "All") that filter the types on the right.
        var caption = new TextBlock { Text = Loc.T("kindPicker.activities"), Margin = new Thickness(4, 0, 0, 8) };
        caption.Classes.Add("secondary");
        var filter = new ListBox
        {
            Background = Brushes.Transparent,
            ItemsSource = new[] { new FilterEntry("kindPicker.inProject", null, InProject: true), new FilterEntry("kindPicker.all", null) }
                .Concat(ProjectProfiles.All.Select(profile => new FilterEntry(profile.LabelKey, profile))).ToList(),
        };
        AutomationProperties.SetName(filter, Loc.T("project.profile"));
        filter.SelectionChanged += (_, _) =>
        {
            if (filter.SelectedItem is FilterEntry entry)
            {
                ApplyFilter(entry); // a ticked type that the filter hides stays ticked
            }
        };
        var left = new DockPanel { Margin = new Thickness(24, 8, 8, 16) };
        DockPanel.SetDock(caption, Dock.Top);
        left.Children.Add(caption);
        left.Children.Add(filter);

        // Right: the document types.
        var hint = new TextBlock { Text = Loc.T("kindPicker.hint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        hint.Classes.Add("secondary");
        var right = new ScrollViewer
        {
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new StackPanel { Margin = new Thickness(8, 8, 24, 16), Children = { hint, rows } },
        };

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("210,*") };
        body.Children.Add(left);
        Grid.SetColumn(right, 1);
        body.Children.Add(right);

        // Footer
        _ok = new Button { Content = Loc.T("common.ok"), Width = 96, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        _ok.Classes.Add("accent");
        _ok.Click += (_, _) => Close((IReadOnlyList<DocumentKind>)[.. _boxes.Where(p => p.Value.IsChecked == true).Select(p => p.Key)]);
        var cancel = new Button { Content = Loc.T("common.cancel"), Width = 96, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        var footer = new Border
        {
            Padding = new Thickness(24, 12),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { _ok, cancel },
            },
        };
        footer.Bind(Border.BorderBrushProperty, footer.GetResourceObservable("BorderBrush"));

        var layout = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(body);
        Content = layout;

        filter.SelectedIndex = 0;
        UpdateOk();
    }

    private Border BuildCard(KindRowViewModel kind)
    {
        var box = new CheckBox { IsChecked = kind.IsEnabled, VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        box.IsCheckedChanged += (_, _) => UpdateOk();
        AutomationProperties.SetName(box, kind.Title);
        _boxes[kind.Kind] = box;

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = kind.Title });
        var purpose = new TextBlock { Text = kind.Purpose, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
        purpose.Classes.Add("secondary");
        text.Children.Add(purpose);

        var icon = new TextBlock
        {
            Text = IconGlyphConverter.GlyphOf(kind.Icon),
            FontSize = 20,
            Margin = new Thickness(0, 0, 12, 0),
            Foreground = (IBrush?)HexColorConverter.Instance.Convert(kind.Color, typeof(IBrush), null, System.Globalization.CultureInfo.InvariantCulture),
        };
        icon.Classes.Add("icon");

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(box, 2);
        grid.Children.Add(box);

        var card = new Border
        {
            Child = grid,
            Padding = new Thickness(14, 10),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("PanelBrush"));
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("BorderBrush"));
        card.PointerReleased += (_, e) =>
        {
            if (!IsInsideCheckBox(e.Source))
            {
                box.IsChecked = box.IsChecked != true; // a click anywhere on the row ticks the box
            }
        };
        return card;
    }

    private void ApplyFilter(FilterEntry entry)
    {
        foreach (var (kind, card) in _cards)
        {
            card.IsVisible = entry.InProject ? _inProject.Contains(kind) : entry.Profile is null || entry.Profile.Kinds.Contains(kind);
        }
    }

    private static bool IsInsideCheckBox(object? source)
    {
        for (var element = source as Visual; element is not null; element = element.GetVisualParent())
        {
            if (element is CheckBox)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A project always has at least one type.</summary>
    private void UpdateOk() => _ok.IsEnabled = _boxes.Values.Any(b => b.IsChecked == true);
}
