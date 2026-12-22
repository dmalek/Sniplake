using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.Tests;

public sealed class OpenDocumentRegistryTests
{
    private static object NewRepository() => new();

    [Fact]
    public void A_document_open_in_a_window_is_activated_instead_of_registered_again()
    {
        var registry = new OpenDocumentRegistry();
        var repository = NewRepository();
        var activated = 0;

        Assert.True(registry.TryRegister(repository, "Alpha/notes/one.md", () => activated++));
        Assert.False(registry.TryRegister(repository, "alpha/NOTES/one.md", () => { }));
        Assert.True(registry.TryActivate(repository, "ALPHA/notes/one.md"));

        Assert.Equal(1, activated);
    }

    [Fact]
    public void A_closed_window_frees_the_document()
    {
        var registry = new OpenDocumentRegistry();
        var repository = NewRepository();
        registry.TryRegister(repository, "Alpha/notes/one.md", () => { });

        registry.Unregister(repository, "Alpha/notes/one.md");

        Assert.False(registry.IsOpen(repository, "Alpha/notes/one.md"));
        Assert.False(registry.TryActivate(repository, "Alpha/notes/one.md"));
    }

    [Fact]
    public void The_same_path_in_another_workspace_is_another_document()
    {
        var registry = new OpenDocumentRegistry();
        registry.TryRegister(NewRepository(), "Alpha/notes/one.md", () => { });

        Assert.False(registry.IsOpen(NewRepository(), "Alpha/notes/one.md"));
    }
}
