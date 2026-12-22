using Avalonia.Controls;
using Sniplake.ViewModels.Layout;

namespace Sniplake.Controls;

/// <summary>The View menu: an entry that is only a line (<see cref="ViewMenuEntry.IsSeparator"/>) becomes a separator, not an item.</summary>
public sealed class ViewMenuItem : MenuItem
{
    private const string SeparatorKey = "separator";

    protected override Type StyleKeyOverride => typeof(MenuItem);

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
    {
        if (item is ViewMenuEntry { IsSeparator: true })
        {
            recycleKey = SeparatorKey;
            return true;
        }

        return base.NeedsContainerOverride(item, index, out recycleKey);
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) =>
        recycleKey is SeparatorKey ? new Separator() : base.CreateContainerForItemOverride(item, index, recycleKey);
}
