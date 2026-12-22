namespace Sniplake.ViewModels.Editor;

/// <summary>
/// The editor of a page that edits text files of its own (the templates, the actions): the same editor as the one of the documents,
/// with the saving left to the page (<c>save</c> returns whether the text was saved).
/// </summary>
public sealed class PageTextEditor(Func<Task<bool>> save) : MarkdownEditingViewModel
{
    /// <summary>Raised when the text, whether it is saved or whether something is open changed.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Shows this text as the saved one (a template or an action that was just read).</summary>
    public void Open(string text)
    {
        SavedText = text;
        HasDocument = true;
        if (string.Equals(LoadedText, text, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(LoadedText)); // the box may hold other text than LoadedText; make the view set it again
        }

        LoadedText = text;
        Text = text;
        IsPeekOpen = false; // another text: the block preview goes away
        PeekMarkdown = string.Empty;
        NotifyChanged();
    }

    /// <summary>Nothing is open: the box is empty.</summary>
    public void Close()
    {
        SavedText = string.Empty;
        HasDocument = false;
        IsPeekOpen = false;
        PeekMarkdown = string.Empty;
        LoadedText = string.Empty;
        Text = string.Empty;
        NotifyChanged();
    }

    /// <summary>What is in the box counts as saved (its file is gone, so nothing is left to lose).</summary>
    public void AcceptText()
    {
        SavedText = Text;
        NotifyChanged();
    }

    public override Task<bool> TrySaveAsync() => save();

    protected override void OnEditingStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    private void NotifyChanged()
    {
        OnPropertyChanged(nameof(IsDirty));
        SaveCommand.NotifyCanExecuteChanged();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
