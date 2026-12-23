using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentsWatcherTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RootFolderPaths _paths = new();
    private readonly DocumentIndex _index;
    private readonly DocumentsWatcher _watcher;

    public DocumentsWatcherTests()
    {
        _paths.Set(_temp.Path);
        Directory.CreateDirectory(TestFolders.DocumentsPath(_paths));
        var serializer = new DocumentSerializer();
        _index = new DocumentIndex(new DocumentRepository(FolderPathResolver.ForProjects(_paths), serializer));
        _watcher = new DocumentsWatcher(_paths, _index, TimeSpan.FromMilliseconds(50));
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _temp.Dispose();
    }

    private string DocumentPath(string relative) =>
        Path.Combine(TestFolders.DocumentsPath(_paths), relative.Replace('/', Path.DirectorySeparatorChar));

    private static async Task<bool> WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }
            await Task.Delay(50);
        }
        return condition();
    }

    private IEnumerable<string> Titles => _index.Documents.Select(n => n.Document.Title);

    [Fact]
    public async Task NewChangedAndDeletedFiles_AreReflectedInTheIndex()
    {
        await _index.ReloadAsync();
        _watcher.Start();

        await File.WriteAllTextAsync(DocumentPath("a.md"), "---\n_title: Prvi\n---\nbody");
        Assert.True(await WaitUntil(() => Titles.Contains("Prvi")), "created document was not indexed");

        await File.WriteAllTextAsync(DocumentPath("a.md"), "---\n_title: Drugi\n---\nbody");
        Assert.True(await WaitUntil(() => Titles.SequenceEqual(new[] { "Drugi" })), "changed document was not updated");

        File.Delete(DocumentPath("a.md"));
        Assert.True(await WaitUntil(() => !Titles.Any()), "deleted document was not removed");
    }

    [Fact]
    public async Task DocumentsInNewSubfolders_AreFound_AndFolderDeleteRemovesThem()
    {
        await _index.ReloadAsync();
        _watcher.Start();

        Directory.CreateDirectory(DocumentPath("SQL/MSSQL"));
        await File.WriteAllTextAsync(DocumentPath("SQL/MSSQL/idx.md"), "---\n_title: Indeks\n---\n");
        Assert.True(await WaitUntil(() => Titles.Contains("Indeks")));

        Directory.Delete(DocumentPath("SQL"), recursive: true);
        Assert.True(await WaitUntil(() => !Titles.Any()), "documents of a deleted folder were not removed");
    }

    [Fact]
    public async Task RenamedAndMovedFiles_AreTrackedUnderTheirNewPath()
    {
        await File.WriteAllTextAsync(DocumentPath("old.md"), "---\n_title: Pomaknuta\n---\n");
        Directory.CreateDirectory(DocumentPath("Mapa"));
        await _index.ReloadAsync();
        _watcher.Start();

        File.Move(DocumentPath("old.md"), DocumentPath("Mapa/new.md"));

        Assert.True(await WaitUntil(() =>
            _index.Documents.Select(n => n.Document.RelativePath).SequenceEqual(new[] { "Mapa/new.md" })));
    }

    [Fact]
    public async Task TemporaryAndHiddenFiles_AreIgnored()
    {
        await _index.ReloadAsync();
        var changes = 0;
        _index.Changed += (_, _) => Interlocked.Increment(ref changes);
        _watcher.Start();

        await File.WriteAllTextAsync(DocumentPath("x.md.tmp"), "temp");
        await File.WriteAllTextAsync(DocumentPath(".hidden.md"), "hidden");
        await Task.Delay(500);

        Assert.Equal(0, changes);
        Assert.Empty(_index.Documents);
    }

    [Fact]
    public async Task InvalidDocument_IsReportedAsError_NotIndexed()
    {
        await _index.ReloadAsync();
        _watcher.Start();

        await File.WriteAllTextAsync(DocumentPath("bad.md"), "---\n_title: [oops\n---\n");

        Assert.True(await WaitUntil(() => _index.Errors.Any(e => e.RelativePath == "bad.md")));
        Assert.Empty(_index.Documents);
    }

    [Fact]
    public void Start_WithoutDocumentsFolder_DoesNothing()
    {
        using var temp = new TempDirectory();
        var paths = new RootFolderPaths();
        paths.Set(Path.Combine(temp.Path, "missing"));
        using var watcher = new DocumentsWatcher(paths, _index);

        watcher.Start(); // must not throw
    }

    [Fact]
    public async Task ChangesProcessed_ReportsChangedDocumentsAndFolders()
    {
        var reports = new List<(bool Full, string[] Documents)>();
        _watcher.ChangesProcessed += (full, documents) => { lock (reports) { reports.Add((full, documents.ToArray())); } };
        _watcher.Start();

        await File.WriteAllTextAsync(DocumentPath("b.md"), "---\n_title: B\n---\nbody");
        Assert.True(await WaitUntil(() => { lock (reports) { return reports.Any(r => !r.Full && r.Documents.Contains("b.md")); } }));

        Directory.CreateDirectory(DocumentPath("nova"));
        Assert.True(await WaitUntil(() => { lock (reports) { return reports.Any(r => r.Full); } }));
    }
}
