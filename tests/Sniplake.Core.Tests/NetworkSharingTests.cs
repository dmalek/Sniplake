using System.Net;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Sharing;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class NetworkSharingTests
{
    private const string Workspace = "Work";

    private sealed class Clock(DateTime utc) : TimeProvider
    {
        public DateTime Utc { get; set; } = utc;

        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();
        public Clock Time { get; } = new(new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc));
        public DocumentRepository Repository { get; }
        public RootFolderPaths Paths { get; } = new();
        public ShareLinkStore Links { get; }
        public SharedPageService Pages { get; }
        public string ActiveWorkspace { get; set; } = Workspace;
        public string LinksPath => Path.Combine(_temp.Path, "shares.json");

        public Fixture()
        {
            var paths = Paths;
            paths.Set(_temp.Path);
            Repository = new DocumentRepository(TestFolders.Documents(paths), new DocumentSerializer());
            Links = new ShareLinkStore(LinksPath, Time);
            Pages = new SharedPageService(Links, Repository, () => ActiveWorkspace, time: Time);
        }

        public async Task<Document> SaveAsync(string title, string content, string folder = "", Action<Document>? edit = null)
        {
            var document = new Document { Title = title, Content = content, FolderPath = folder };
            edit?.Invoke(document);
            await Repository.SaveAsync(document);
            return document;
        }

        public ShareLink Share(Document document, TimeSpan? lifetime = null) =>
            Links.Share(Workspace, document.RelativePath!, document.Title, lifetime);

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Share_SameDocumentTwice_ReturnsExistingLink()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("A", "text");

        var first = f.Share(document);
        var second = f.Share(document, TimeSpan.FromDays(1));

        Assert.Equal(first.Token, second.Token);
        Assert.Single(f.Links.Links);
        Assert.True(first.Token.Length >= 32);
    }

    [Fact]
    public async Task Share_WhenLinkExpires_RaisesChanged()
    {
        using var temp = new TempDirectory();
        var store = new ShareLinkStore(Path.Combine(temp.Path, "shares.json"));
        store.Share(Workspace, "a.md", "A", TimeSpan.FromMilliseconds(200));
        var raised = new TaskCompletionSource();
        store.Changed += (_, _) => raised.TrySetResult(); // subscribed after Share, so only the expiry raises it

        var done = await Task.WhenAny(raised.Task, Task.Delay(5000));

        Assert.Same(raised.Task, done);
        Assert.Empty(store.Links);
    }

    [Fact]
    public async Task Share_WithPreparedToken_UsesIt()
    {
        using var f = new Fixture();
        var token = ShareLinkStore.NewToken();

        var link = f.Links.Share(Workspace, (await f.SaveAsync("A", "x")).RelativePath!, "A", null, token);

        Assert.Equal(token, link.Token);
        Assert.NotEqual(token, f.Links.Share(Workspace, (await f.SaveAsync("B", "x")).RelativePath!, "B", null, "kratko").Token);
    }

    [Fact]
    public async Task SetExpiry_ExtendsAndShortensFromNow()
    {
        using var f = new Fixture();
        var link = f.Share(await f.SaveAsync("A", "x"), TimeSpan.FromMinutes(5));

        Assert.True(f.Links.SetExpiry(link.Token, TimeSpan.FromHours(8)));
        Assert.Equal(f.Time.Utc.AddHours(8), f.Links.FindActive(link.Token)!.ExpiresUtc);

        Assert.True(f.Links.SetExpiry(link.Token, null));
        Assert.Null(f.Links.FindActive(link.Token)!.ExpiresUtc);

        f.Links.Revoke(link.Token);
        Assert.False(f.Links.SetExpiry(link.Token, TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task Links_AreLongAndDifferent()
    {
        using var f = new Fixture();
        var a = f.Share(await f.SaveAsync("A", "x"));
        var b = f.Share(await f.SaveAsync("B", "x"));

        Assert.NotEqual(a.Token, b.Token);
        Assert.All(new[] { a.Token, b.Token }, t => Assert.Matches("^[A-Za-z0-9_-]{32}$", t));
    }

    [Fact]
    public async Task Links_SurviveRestart_AndExpiredOnesAreDropped()
    {
        using var f = new Fixture();
        var keep = f.Share(await f.SaveAsync("A", "x"));
        f.Share(await f.SaveAsync("B", "x"), TimeSpan.FromDays(1));

        f.Time.Utc = f.Time.Utc.AddDays(2);
        var reloaded = new ShareLinkStore(f.LinksPath, f.Time);

        Assert.Equal(keep.Token, Assert.Single(reloaded.Links).Token);
        Assert.Equal(1, reloaded.ActiveCount);
    }

    [Fact]
    public async Task Revoke_StopsLinkAtOnce()
    {
        using var f = new Fixture();
        var link = f.Share(await f.SaveAsync("A", "x"));

        Assert.True(f.Links.Revoke(link.Token));

        Assert.Equal(0, f.Links.ActiveCount);
        Assert.Equal(SharedPageStatus.Stopped, (await f.Pages.GetAsync(link.Token, true)).Status);
    }

    [Fact]
    public async Task RevokeUnderFolder_StopsOnlyDocumentsInThatFolderAndBelow()
    {
        using var f = new Fixture();
        var inside = f.Share(await f.SaveAsync("A", "x", "Work"));
        var nested = f.Share(await f.SaveAsync("B", "x", "Work/Sql"));
        var sibling = f.Share(await f.SaveAsync("C", "x", "Workshop"));
        var root = f.Share(await f.SaveAsync("D", "x"));

        Assert.Equal(2, f.Links.RevokeUnderFolder(Workspace, "Work"));

        Assert.Null(f.Links.FindActive(inside.Token));
        Assert.Null(f.Links.FindActive(nested.Token));
        Assert.NotNull(f.Links.FindActive(sibling.Token));
        Assert.NotNull(f.Links.FindActive(root.Token));
    }

    [Fact]
    public async Task Page_ShowsTitleTagsAndContent_AndRecordsOpen()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("Moj <b>naslov</b>", "```sql\nSELECT 1;\n```\n\nFill in {{name}}.", edit: n =>
        {
            n.Tags.Add("sql");
        });
        var link = f.Share(document);

        var result = await f.Pages.GetAsync(link.Token, recordOpen: true);

        Assert.Equal(SharedPageStatus.Ok, result.Status);
        Assert.Contains("Moj &lt;b&gt;naslov&lt;/b&gt;", result.Html);
        Assert.Contains("SELECT 1;", result.Html);
        Assert.Contains("<span class=\"tag\">sql</span>", result.Html);
        Assert.Contains("<mark class=\"ph\">{{name}}</mark>", result.Html);
        Assert.Contains("class=\"cp\"", result.Html);
        Assert.NotNull(f.Links.FindActive(link.Token)!.LastOpenedUtc);
    }

    [Fact]
    public async Task Page_HasNoNavigationOrPaths()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("A", "text", folder: "Tajna/Mapa");
        await f.SaveAsync("Other", "other");
        var link = f.Share(document);

        var html = (await f.Pages.GetAsync(link.Token, false)).Html;

        Assert.DoesNotContain("Tajna", html);
        Assert.DoesNotContain("Other", html);
        Assert.DoesNotContain("<nav", html);
    }

    [Fact]
    public async Task Link_ToSharedDocument_PointsToItsLink()
    {
        using var f = new Fixture();
        var target = await f.SaveAsync("Target", "t", folder: "B");
        var targetLink = f.Share(target);
        var source = await f.SaveAsync("Source", "See [target](../B/" + target.FileName + ").", folder: "A");
        var link = f.Share(source);

        var html = (await f.Pages.GetAsync(link.Token, false)).Html;

        Assert.Contains("href=\"/s/" + targetLink.Token + "\"", html);
    }

    [Fact]
    public async Task Link_ToNotSharedDocument_RevealsNothingAboutTarget()
    {
        using var f = new Fixture();
        var target = await f.SaveAsync("Povjerljivi naslov", "t", folder: "Skrivena");
        var source = await f.SaveAsync("Source", "See [click here](../Skrivena/" + target.FileName + " \"Povjerljivi naslov\").", folder: "A");
        var link = f.Share(source);

        var html = (await f.Pages.GetAsync(link.Token, false)).Html;

        Assert.Contains("click here", html);
        Assert.Contains("class=\"inert\"", html);
        Assert.DoesNotContain("Skrivena", html);
        Assert.DoesNotContain("Povjerljivi", html);
        Assert.DoesNotContain(target.FileName!, html);
    }

    [Fact]
    public async Task Page_OtherWorkspaceActive_IsUnavailableAndKeepsLink()
    {
        using var f = new Fixture();
        var link = f.Share(await f.SaveAsync("A", "x"));

        f.ActiveWorkspace = "Home";
        var result = await f.Pages.GetAsync(link.Token, false);

        Assert.Equal(SharedPageStatus.Unavailable, result.Status);
        Assert.NotNull(f.Links.FindActive(link.Token));
    }

    [Fact]
    public async Task Page_DocumentDeleted_IsGoneAndRevokesLink()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("A", "x");
        var link = f.Share(document);

        await f.Repository.DeleteAsync(document);
        var result = await f.Pages.GetAsync(link.Token, false);

        Assert.Equal(SharedPageStatus.Gone, result.Status);
        Assert.Null(f.Links.FindActive(link.Token));
        Assert.Equal(SharedPageStatus.Stopped, (await f.Pages.GetAsync(link.Token, false)).Status);
    }

    [Fact]
    public async Task Page_ExpiredOrUnknownLink_LooksTheSame()
    {
        using var f = new Fixture();
        var link = f.Share(await f.SaveAsync("A", "x"), TimeSpan.FromDays(1));

        f.Time.Utc = f.Time.Utc.AddDays(2);
        var expired = await f.Pages.GetAsync(link.Token, false);
        var unknown = await f.Pages.GetAsync("nepostojeci-token-nepostojeci-token", false);

        Assert.Equal(SharedPageStatus.Stopped, expired.Status);
        Assert.Equal(expired.Html, unknown.Html);
    }

    [Fact]
    public async Task Page_DrawsDiagramsOnlyWhenScriptsAreConfigured()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("A", "```mermaid\ngraph TD; A-->B;\n```");
        var link = f.Share(document);
        var with = new SharedPageService(f.Links, f.Repository, () => Workspace, null, f.Time, "/a/mermaid.min.js");

        var plain = (await f.Pages.GetAsync(link.Token, false)).Html;
        var drawn = (await with.GetAsync(link.Token, false)).Html;

        Assert.DoesNotContain("mermaid.min.js", plain);
        Assert.Contains("<script src=\"/a/mermaid.min.js\">", drawn);
        Assert.Contains("securityLevel:'strict'", drawn);
    }

    [Fact]
    public async Task Page_ShowsLogoBeforeNameOnlyWhenConfigured()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("A", "text");
        var link = f.Share(document);
        var with = new SharedPageService(f.Links, f.Repository, () => Workspace, null, f.Time, null, "/a/logo.png");

        var plain = (await f.Pages.GetAsync(link.Token, false)).Html;
        var branded = (await with.GetAsync(link.Token, false)).Html;
        var stopped = (await with.GetAsync("nepostojeci-token-nepostojeci-token", false)).Html;

        Assert.DoesNotContain("<img", plain);
        Assert.Contains("<a class=\"brand\" href=\"https://sniplake.com\" target=\"_blank\" rel=\"noopener\"><img class=\"logo\" src=\"/a/logo.png\"", branded);
        Assert.Contains("src=\"/a/logo.png\"", stopped); // the pages without a document carry it too
    }

    [Fact]
    public async Task Version_ChangesWhenDocumentIsSaved()
    {
        using var f = new Fixture();
        var document = await f.SaveAsync("A", "first");
        var link = f.Share(document);

        var before = await f.Pages.GetVersionAsync(link.Token);
        document.Content = "second";
        await f.Repository.SaveAsync(document);
        var after = await f.Pages.GetVersionAsync(link.Token);
        f.Links.Revoke(link.Token);

        Assert.NotEqual(before, after);
        Assert.Equal("stopped", await f.Pages.GetVersionAsync(link.Token));
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.4.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("169.254.1.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("2001:4860:4860::8888", false)]
    [InlineData("::ffff:192.168.1.5", true)]
    [InlineData("::ffff:8.8.8.8", false)]
    public void LocalNetworkAddress_OnlyPrivateRanges(string address, bool expected) =>
        Assert.Equal(expected, LocalNetworkAddress.IsLocal(IPAddress.Parse(address)));
}
