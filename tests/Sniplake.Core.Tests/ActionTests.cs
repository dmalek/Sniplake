using Sniplake.Core.Actions;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ActionTests
{
    private static readonly ActionPromptTexts Texts = new(
        "Read {0}, apply to the document {1} ({2})",
        "Read {0}, apply to the documents {1} ({2})");

    private static Document ActionFile(string title, string folder = "", string content = "") =>
        new() { Title = title, FolderPath = folder, FileName = title + ".md", Content = content };

    [Fact]
    public void Prompt_for_one_document_quotes_the_names()
    {
        var prompt = ActionPromptBuilder.Build("Analyze", ["Plans/x.md"], "Sniplake", Texts);

        Assert.Equal("Read \"Analyze\", apply to the document \"Plans/x.md\" (\"Sniplake\")", prompt);
    }

    [Fact]
    public void Prompt_for_several_documents_separates_them_with_commas()
    {
        var prompt = ActionPromptBuilder.Build("Review", ["A.md", "B.md"], "P", Texts);

        Assert.Equal("Read \"Review\", apply to the documents \"A.md\", \"B.md\" (\"P\")", prompt);
    }

    [Fact]
    public void Quotes_inside_names_are_escaped()
    {
        var prompt = ActionPromptBuilder.Build("Say \"hi\"", ["a.md"], "P", Texts);

        Assert.Contains("\"Say \\\"hi\\\"\"", prompt);
    }

    [Fact]
    public void Prompt_needs_a_document()
    {
        Assert.Throws<ArgumentException>(() => ActionPromptBuilder.Build("A", [], "P", Texts));
    }

    private static Document Document(string project, string folder, string title) =>
        new() { Title = title, FolderPath = folder.Length == 0 ? project : project + "/" + folder, FileName = title + ".md" };

    [Fact]
    public void Documents_are_named_by_title_and_the_project_is_the_first_folder()
    {
        var document = Document("Sniplake", "Plans", "Ideas");

        Assert.Equal(["Ideas"], ActionPromptBuilder.DocumentNames([document], [document]));
        Assert.Equal("Sniplake", ActionPromptBuilder.ProjectOf(document));
    }

    [Fact]
    public void A_title_shared_in_the_project_is_given_with_its_folder()
    {
        var plan = Document("P", "Plans", "Review");
        var document = Document("P", "Notes", "Review");
        var other = Document("Q", "Notes", "Review");

        var names = ActionPromptBuilder.DocumentNames([plan, document, other], [plan, document, other]);

        Assert.Equal(["Plans/Review", "Notes/Review", "Review"], names);
    }

    [Fact]
    public void Every_file_of_the_actions_folder_is_an_action_with_its_instructions()
    {
        var root = ActionCatalog.Build([ActionFile("A", "", "  Do this.\n"), ActionFile("B")]);

        Assert.Equal(["A", "B"], root.Actions.Select(a => a.Title));
        Assert.Equal("Do this.", root.Actions[0].Instructions);
    }

    [Fact]
    public void The_menu_follows_the_folders()
    {
        var root = ActionCatalog.Build(
        [
            ActionFile("Analyze", "Workflow"),
            ActionFile("Build", "Develop/Deep"),
            ActionFile("Top"),
        ]);

        Assert.Equal(["Develop", "Workflow"], root.Folders.Select(f => f.Name));
        Assert.Equal("Develop/Deep", root.Folders[0].Folders[0].Path);
        Assert.Equal(["Analyze"], root.Folders[1].Actions.Select(a => a.Title));
        Assert.Equal(["Top"], root.Actions.Select(a => a.Title));
    }

    [Fact]
    public void Duplicate_titles_are_named_with_their_folder()
    {
        var root = ActionCatalog.Build(
        [
            ActionFile("Review", "Workflow"),
            ActionFile("Review", "Develop"),
            ActionFile("Unique", "Workflow"),
        ]);

        Assert.Equal("Develop/Review", root.Folders[0].Actions[0].PromptName);
        Assert.Equal("Workflow/Review", root.Folders[1].Actions[0].PromptName);
        Assert.Equal("Unique", root.Folders[1].Actions[1].PromptName);
    }

    [Fact]
    public void Deleted_documents_are_not_actions()
    {
        var deleted = ActionFile("D");
        deleted.Location = "actions/D.md";

        Assert.True(ActionCatalog.Build([deleted]).IsEmpty);
    }

    [Fact]
    public async Task The_actions_folder_is_read_from_disk()
    {
        using var temp = new TempDirectory();
        await new RootFolderService().EnsureStructureAsync(temp.Path);
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        Directory.CreateDirectory(Path.Combine(paths.Actions, "Workflow"));
        File.WriteAllText(Path.Combine(paths.Actions, "Workflow", "Review.md"), "---\n_title: Review\n---\nCheck the facts.");
        File.WriteAllText(Path.Combine(paths.Actions, "Top.md"), "---\n_title: Top\n---\nSummarize.");

        var root = await ActionCatalog.LoadAsync(paths, new DocumentSerializer());

        Assert.Equal(["Top"], root.Actions.Select(a => a.Title));
        Assert.Equal("Check the facts.", root.Folders[0].Actions[0].Instructions);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("hr")]
    public void Every_language_has_the_same_built_in_actions_with_a_title_and_a_prompt(string language)
    {
        var english = DefaultActions.All("en");
        var actions = DefaultActions.All(language);

        Assert.NotEmpty(english);
        Assert.Equal(english.Select(a => a.Key).Order(), actions.Select(a => a.Key).Order());
        Assert.All(actions, a =>
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Title));
            Assert.False(string.IsNullOrWhiteSpace(a.Instructions));
        });
    }

    [Fact]
    public async Task A_built_in_action_is_written_to_the_actions_folder_and_read_as_an_action()
    {
        using var temp = new TempDirectory();
        await new RootFolderService().EnsureStructureAsync(temp.Path);
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var serializer = new DocumentSerializer();
        Assert.Empty(Directory.GetFiles(paths.Actions, "*.md", SearchOption.AllDirectories)); // nothing is created on its own
        var action = DefaultActions.All("en").First();

        var path = await new ActionFileService(paths, serializer).AddDefaultAsync(action);

        Assert.True(File.Exists(Path.Combine(paths.Actions, path)));
        var item = Assert.Single((await ActionCatalog.LoadAsync(paths, serializer)).Actions);
        Assert.Equal(action.Title, item.Title);
        Assert.Equal(action.Instructions, item.Instructions);
    }
}
