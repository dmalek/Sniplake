using CommunityToolkit.Mvvm.ComponentModel;

namespace Sniplake.ViewModels.Editor;

/// <summary>One row of the legend of the authorship view: an author, their colour and the share of the text they wrote.</summary>
public sealed partial class AuthorLegendItem(string key, string label, string color, string share) : ObservableObject
{
    /// <summary>What the marks of the page are matched with (<c>AuthorshipOwner.AuthorKey</c>).</summary>
    public string Key { get; } = key;

    public string Label { get; } = label;

    /// <summary>The colour of the author, <c>#rrggbb</c>.</summary>
    public string Color { get; } = color;

    /// <summary>"3 blocks · 40 %".</summary>
    public string Share { get; } = share;

    /// <summary>The blocks of this author are dimmed in the text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Opacity))]
    private bool _isHidden;

    /// <summary>The row is faded while the author is switched off.</summary>
    public double Opacity => IsHidden ? 0.4 : 1;
}
