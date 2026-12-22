using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentLocationTests
{
    [Fact]
    public async Task A_live_document_never_carries_a_location()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(temp.Path);
        var repo = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
        var document = new Document { Title = "Prvi", Location = "projects/Stari/prvi.md" };

        await repo.SaveAsync(document);

        var text = await File.ReadAllTextAsync(Path.Combine(temp.Path, TestFolders.FolderName, "prvi.md"));
        Assert.DoesNotContain("_location", text);
        Assert.Null(document.Location);
    }

    [Fact]
    public void The_location_survives_a_round_trip_through_the_serializer()
    {
        var serializer = new DocumentSerializer();
        var text = serializer.Serialize(new Document { Title = "Prvi", Location = "projects/P/plan.md" });

        var document = serializer.Parse(text, "prvi");

        Assert.Equal("projects/P/plan.md", document.Location);
        Assert.False(document.Fields.ContainsKey(DocumentHeaderKeys.Location));
    }
}
