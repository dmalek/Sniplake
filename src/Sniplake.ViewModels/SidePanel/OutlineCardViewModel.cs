using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.SidePanel;

/// <summary>The headings of the open text; choosing one puts the cursor on its line.</summary>
public sealed partial class OutlineCardViewModel : SideCardViewModel
{
    private readonly DocumentEditorViewModel _editor;

    public OutlineCardViewModel(DocumentEditorViewModel editor)
        : base("outline", Loc.T("main.sideOutline"), "outline")
    {
        _editor = editor;
        _emptyText = Loc.T("outlinePanel.none");
        _editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DocumentEditorViewModel.Text) or nameof(DocumentEditorViewModel.HasDocument))
            {
                Update();
            }
        };
        Update();
    }

    public ObservableCollection<OutlineItem> Headings { get; } = [];

    /// <summary>Shown instead of the headings: no document open, or no headings in it. Empty while there are headings.</summary>
    [ObservableProperty]
    private string _emptyText;

    [RelayCommand]
    private void GoTo(OutlineItem item) => _editor.GoToLine(item.Line);

    private void Update()
    {
        var headings = _editor.HasDocument ? OutlineParser.Parse(_editor.Text) : [];
        if (!headings.SequenceEqual(Headings))
        {
            Headings.Clear();
            foreach (var heading in headings)
            {
                Headings.Add(heading);
            }
        }

        EmptyText = headings.Count > 0 ? string.Empty : Loc.T(_editor.HasDocument ? "outlinePanel.empty" : "outlinePanel.none");
    }
}
