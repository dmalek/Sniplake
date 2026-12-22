using System.Runtime.CompilerServices;

namespace Sniplake.ViewModels.Layout;

/// <summary>
/// What the pages that take the place of the folders, the list and the editor (search, templates, actions) share: hiding those
/// panes and putting them back. Which page hid a pane last is remembered with how the pane was before any page hid it, so that
/// moving from one page straight to another (the one that is left may be told after the one that is entered) leaves the panes
/// as they were when the person comes back to the workbench.
/// </summary>
internal static class PageHiding
{
    private sealed class Hidden(bool wasVisible, object owner)
    {
        public bool WasVisible { get; } = wasVisible;

        public object Owner { get; set; } = owner;
    }

    private static readonly ConditionalWeakTable<PaneViewModel, Hidden> State = new();

    public static void Hide(object owner, IEnumerable<PaneViewModel> panes)
    {
        foreach (var pane in panes)
        {
            if (State.TryGetValue(pane, out var hidden))
            {
                hidden.Owner = owner; // another page hid it first: keep how it was before, but this page holds it now
            }
            else
            {
                State.Add(pane, new Hidden(pane.IsVisible, owner));
            }

            pane.IsVisible = false;
        }
    }

    public static void Restore(object owner, IEnumerable<PaneViewModel> panes)
    {
        foreach (var pane in panes)
        {
            if (State.TryGetValue(pane, out var hidden) && ReferenceEquals(hidden.Owner, owner))
            {
                State.Remove(pane);
                pane.IsVisible = hidden.WasVisible;
            }
        }
    }
}
