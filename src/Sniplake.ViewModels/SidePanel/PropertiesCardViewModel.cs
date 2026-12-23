using System.Collections.ObjectModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.SidePanel;

public sealed record PropertyRow(string Label, string Value);

/// <summary>The properties of the open document (read only): where it is, its status, dates and who changed it.</summary>
public sealed class PropertiesCardViewModel : SideCardViewModel
{
    private readonly DocumentEditorViewModel _editor;

    public PropertiesCardViewModel(DocumentEditorViewModel editor)
        : base("properties", Loc.T("main.sideProperties"), "info")
    {
        _editor = editor;
        _editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DocumentEditorViewModel.OpenedDocument))
            {
                Update();
            }
        };
        Update();
    }

    public ObservableCollection<PropertyRow> Rows { get; } = [];

    /// <summary>Shown instead of the rows while no document is open.</summary>
    public string EmptyText { get; private set; } = Loc.T("props.empty");

    public bool IsEmpty => Rows.Count == 0;

    private void Update()
    {
        Rows.Clear();
        if (_editor.OpenedDocument is { } document)
        {
            Add("common.title", document.Title);
            Add("props.kind", Loc.T("props.type.document"));
            Add("props.location", document.FolderPath);
            Add("props.status", Loc.T($"status.{DocumentStatusField.Get(document).ToString().ToLowerInvariant()}"));

            Add("props.tags", string.Join(", ", document.Tags));
            // The header dates first; the file system's dates when the header has none.
            Add("props.created", Date(document.Created ?? document.FileCreatedUtc?.ToLocalTime()));
            Add("props.createdBy", document.CreatedBy);
            Add("props.changed", Date(document.Updated ?? document.FileLastWriteUtc?.ToLocalTime()));
            Add("props.changedBy", document.UpdatedBy);
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    private void Add(string labelKey, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Rows.Add(new PropertyRow(Loc.T(labelKey), value));
        }
    }

    private static string Date(DateTime? date) => date?.ToString("g") ?? string.Empty;
}
