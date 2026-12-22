using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.Tests;

public sealed class PageTextEditorTests
{
    [Fact]
    public void Opened_text_is_saved_until_it_is_changed_and_saving_goes_through_the_page()
    {
        var saved = 0;
        var editor = new PageTextEditor(() =>
        {
            saved++;
            return Task.FromResult(true);
        });

        editor.Open("---\n_name: A\n---\nbody");
        Assert.True(editor.HasDocument);
        Assert.True(editor.ShowEditor);
        Assert.False(editor.IsDirty);
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.Text += "\nmore";
        Assert.True(editor.IsDirty);
        Assert.True(editor.SaveCommand.CanExecute(null));

        editor.SaveCommand.Execute(null);
        Assert.Equal(1, saved);

        editor.AcceptText();
        Assert.False(editor.IsDirty);
    }

    [Fact]
    public void The_modes_work_like_the_ones_of_the_documents_and_closing_empties_the_editor()
    {
        var editor = new PageTextEditor(() => Task.FromResult(true));
        editor.Open("text");

        editor.TogglePeekCommand.Execute(null);
        Assert.True(editor.IsPeekOpen);
        Assert.True(editor.ShowPeek);

        editor.TogglePreviewCommand.Execute(null);
        Assert.True(editor.ShowPreview);
        Assert.False(editor.ShowEditor);
        Assert.False(editor.ShowPeek); // the block preview goes away in the full preview

        editor.Close();
        Assert.False(editor.HasDocument);
        Assert.Equal(string.Empty, editor.Text);
        Assert.False(editor.IsPeekOpen);
    }
}
