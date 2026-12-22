using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Core.Markdown.Editing;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Sharing;

public enum SharedPageStatus
{
    /// <summary>The document is shown.</summary>
    Ok,

    /// <summary>Unknown, revoked or expired link (deliberately not told apart, so links cannot be guessed).</summary>
    Stopped,

    /// <summary>Another workspace is active, or the document cannot be read right now.</summary>
    Unavailable,

    /// <summary>The document was deleted or moved away; its link has been revoked.</summary>
    Gone,
}

/// <param name="Html">The complete page (for a document or for a message).</param>
/// <param name="Version">Changes whenever what the page shows changes; null unless <paramref name="Status"/> is Ok.</param>
public sealed record SharedPageResult(SharedPageStatus Status, string Html, string? Version);

/// <summary>
/// Builds the page colleagues see for a link. It holds the rules of sharing: only plain documents of the active
/// workspace, no information about documents that are not shared, nothing but the document itself.
/// </summary>
public sealed partial class SharedPageService
{
    private readonly ShareLinkStore _links;
    private readonly IDocumentRepository _repository;
    private readonly Func<string?> _activeWorkspace;
    private readonly MarkdownHtmlRenderer _renderer;
    private readonly TimeProvider _time;
    private readonly string? _mermaidScriptUrl;
    private readonly string? _logoUrl;

    /// <param name="activeWorkspace">Name of the workspace in use.</param>
    /// <param name="highlighter">Colors code blocks (optional; plain code without it).</param>
    /// <param name="mermaidScriptUrl">Address the page loads Mermaid.js from; without it Mermaid blocks stay plain code.</param>
    /// <param name="logoUrl">Address of the application icon shown before the name in the top bar; without it only the name is shown.</param>
    public SharedPageService(
        ShareLinkStore links, IDocumentRepository repository, Func<string?> activeWorkspace,
        MarkdownHtmlRenderer.CodeHighlighter? highlighter = null, TimeProvider? time = null,
        string? mermaidScriptUrl = null, string? logoUrl = null)
    {
        _repository = repository;
        _logoUrl = logoUrl;
        _links = links;
        _activeWorkspace = activeWorkspace;
        _renderer = new MarkdownHtmlRenderer(highlighter);
        _time = time ?? TimeProvider.System;
        _mermaidScriptUrl = mermaidScriptUrl;
    }

    /// <param name="recordOpen">True when a person opens the page (not for the background check of a page that is open).</param>
    public async Task<SharedPageResult> GetAsync(string token, bool recordOpen, CancellationToken cancellationToken = default)
    {
        if (_links.FindActive(token) is not { } link)
        {
            return Message(SharedPageStatus.Stopped, "share.stopped");
        }

        var workspace = _activeWorkspace();
        if (workspace is null || !link.Workspace.Equals(workspace, StringComparison.OrdinalIgnoreCase))
        {
            return Message(SharedPageStatus.Unavailable, "share.unavailableNow");
        }

        Document? document;
        try
        {
            document = await _repository.LoadAsync(link.DocumentPath, cancellationToken);
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Message(SharedPageStatus.Unavailable, "share.unavailableNow"); // e.g. the file is being written
        }

        if (document is null)
        {
            _links.Revoke(token);
            return Message(SharedPageStatus.Gone, "share.gone");
        }

        if (recordOpen)
        {
            _links.MarkOpened(token, document.Title);
        }

        var html = Render(document, workspace);
        return new SharedPageResult(SharedPageStatus.Ok, html.Page, html.Version);
    }

    /// <summary>What the open page polls: the version while the document is shown, otherwise the name of the status.</summary>
    public async Task<string> GetVersionAsync(string token, CancellationToken cancellationToken = default)
    {
        var result = await GetAsync(token, recordOpen: false, cancellationToken);
        return result.Status == SharedPageStatus.Ok ? result.Version! : result.Status.ToString().ToLowerInvariant();
    }

    private (string Page, string Version) Render(Document document, string workspace)
    {
        var path = document.RelativePath;
        var body = _renderer.RenderBody(document.Content, href => RewriteLink(path, href, workspace));
        body = MarkPlaceholders(body);
        body = AddCopyButtons(body);

        var tags = string.Concat(document.Tags.Select(t => "<span class=\"tag\">" + WebUtility.HtmlEncode(t) + "</span>"));
        var changed = (document.Updated ?? document.FileLastWriteUtc?.ToLocalTime())?.ToString("g");

        var main = new StringBuilder();
        main.Append("<header><h1>").Append(WebUtility.HtmlEncode(document.Title)).Append("</h1><div class=\"meta\">")
            .Append("<span class=\"live\" id=\"live\">").Append(WebUtility.HtmlEncode(Loc.T("share.live"))).Append("</span>");
        if (changed is not null)
        {
            main.Append("<span>").Append(WebUtility.HtmlEncode(Loc.F("share.changed", changed))).Append("</span>");
        }

        main.Append(tags).Append("</div></header>");
        main.Append("<article>").Append(body).Append("</article>")
            .Append(MarkdownHtmlRenderer.DiagramScripts(body, _mermaidScriptUrl,
                "(document.documentElement.dataset.theme==='dark'?'dark':'default')"));

        var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(main.ToString())))[..16];
        return (Wrap(document.Title, main.ToString(), version), version);
    }

    /// <summary>The complete page around the given content; a version adds the script for copying and live refresh.</summary>
    private string Wrap(string title, string main, string? version) =>
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">"
        + "<meta name=\"color-scheme\" content=\"light dark\"><meta name=\"robots\" content=\"noindex\"><title>"
        + WebUtility.HtmlEncode(title) + "</title><style>" + MarkdownHtmlRenderer.Css + PageCss + "</style>"
        // The dark rules are a separate sheet that is switched on (media="all") when the dark theme is chosen.
        + "<style id=\"dk\" media=\"not all\">" + MarkdownHtmlRenderer.DarkCss + PageDarkCss + "</style>"
        + "<script>" + ThemeScript + "</script></head><body>"
        + "<div class=\"top\"><a class=\"brand\" href=\"https://sniplake.com\" target=\"_blank\" rel=\"noopener\">" + LogoHtml() + "Sniplake</a><label class=\"sw\" title=\"" + WebUtility.HtmlEncode(Loc.T("share.darkTheme")) + "\">"
        + "<span class=\"ico\" aria-hidden=\"true\">&#9728;</span><input type=\"checkbox\" id=\"themeSwitch\" role=\"switch\" aria-label=\""
        + WebUtility.HtmlEncode(Loc.T("share.darkTheme")) + "\"><span class=\"track\"></span><span class=\"ico\" aria-hidden=\"true\">&#9790;</span></label></div>"
        + "<main>" + main + "</main>"
        + (version is null ? string.Empty : "<script>" + PageScript(version) + "</script>")
        + "<script>" + SwitchScript + "</script></body></html>";

    // The theme is the one the visitor chose last time (kept in the browser), else the one of the system. Runs in the head, before anything is drawn.
    private const string ThemeScript =
        "(function(){var t=null;try{t=localStorage.getItem('sniplake-theme');}catch(e){}"
        + "if(t!=='dark'&&t!=='light'){t=matchMedia('(prefers-color-scheme: dark)').matches?'dark':'light';}"
        + "document.documentElement.dataset.theme=t;document.documentElement.style.colorScheme=t;"
        + "document.getElementById('dk').media=t==='dark'?'all':'not all';})();";

    // Remembers the choice and applies it at once; diagrams are drawn in the theme chosen at load, so a page with some is reloaded.
    private const string SwitchScript =
        "(function(){var s=document.getElementById('themeSwitch');s.checked=document.documentElement.dataset.theme==='dark';"
        + "s.addEventListener('change',function(){var t=s.checked?'dark':'light';try{localStorage.setItem('sniplake-theme',t);}catch(e){}"
        + "document.documentElement.dataset.theme=t;document.documentElement.style.colorScheme=t;document.getElementById('dk').media=s.checked?'all':'not all';"
        + "if(document.querySelector('.mermaid'))location.reload();});})();";

    private const string PageCss = """
        .top { display: flex; align-items: center; justify-content: space-between; margin: -12px -16px 10px; padding: 10px 20px; background: #f3f3f3; border-bottom: 1px solid #ddd; }
        .brand { display: flex; align-items: center; gap: 8px; font-weight: 600; font-size: 16px; color: inherit; text-decoration: none; }
        .logo { width: 24px; height: 24px; border-radius: 5px; }
        .sw { display: flex; align-items: center; gap: 6px; cursor: pointer; font-size: 14px; user-select: none; }
        .sw input { position: absolute; opacity: 0; width: 0; height: 0; }
        .track { width: 36px; height: 20px; border-radius: 10px; background: #aaa; position: relative; transition: background .2s; }
        .track::after { content: ''; position: absolute; top: 2px; left: 2px; width: 16px; height: 16px; border-radius: 50%; background: #fff; transition: left .2s; }
        .sw input:checked + .track { background: #0b61c4; } .sw input:checked + .track::after { left: 18px; }
        .sw input:focus-visible + .track { outline: 2px solid #0b61c4; outline-offset: 2px; }
        main { max-width: 960px; margin: 0 auto; padding: 8px 8px 48px; }
        header h1 { margin-top: .4em; }
        .meta { display: flex; flex-wrap: wrap; gap: 8px 14px; align-items: center; color: #666; font-size: 12.5px; margin-bottom: 14px; }
        .live { color: #0a7d32; font-weight: 600; } .live::before { content: ''; display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: currentColor; margin-right: 5px; }
        .live.off { color: #999; }
        .tag { background: #e8f0fe; color: #1a4fa0; border-radius: 10px; padding: 1px 9px; }
        .blk { position: relative; } .blk .cp { position: absolute; top: 6px; right: 6px; }
        .cp { font: inherit; font-size: 12px; padding: 2px 10px; border: 1px solid #bbb; border-radius: 4px; background: #fff; color: #222; cursor: pointer; }
        .cp:hover { background: #eef; }
        mark.ph { background: #ffe58a; color: #222; border-radius: 3px; padding: 0 2px; }
        a.inert { color: inherit; text-decoration: none; cursor: default; }
        .msg { text-align: center; margin-top: 18vh; font-size: 18px; color: #555; }
        """;

    private const string PageDarkCss = """
        .top { background: #2b2b2b; border-bottom-color: #444; } .track { background: #666; }
        .meta { color: #aaa; } .live { color: #5fd07f; } .live.off { color: #888; }
        .tag { background: #26374f; color: #9cc3ff; }
        .cp { background: #333; color: #e6e6e6; border-color: #666; } .cp:hover { background: #444; }
        mark.ph { background: #6b5a14; color: #fff; }
        pre { background: #f6f8fa; color: #222; border-color: #ccc; } pre code { background: transparent; color: inherit; }
        .msg { color: #bbb; }
        """;

    // Copy buttons and live refresh. The token is read from the address, so it is not embedded anywhere else.
    private static string PageScript(string version)
    {
        var stopped = JsonSerializer.Serialize(Loc.T("share.stopped"));
        var copied = JsonSerializer.Serialize(Loc.T("share.copied"));
        var copy = JsonSerializer.Serialize(Loc.T("share.copy"));
        return "var V='" + version + "',F=0,S=" + stopped + ",C=" + copied + ",K=" + copy + ";"
               + "document.addEventListener('click',function(e){var b=e.target.closest('.cp');if(!b)return;"
               + "var t=b.parentNode.querySelector('pre').innerText;"
               + "(navigator.clipboard?navigator.clipboard.writeText(t):Promise.reject()).catch(function(){var a=document.createElement('textarea');a.value=t;"
               + "document.body.appendChild(a);a.select();document.execCommand('copy');a.remove();}).then(function(){b.textContent=C;setTimeout(function(){b.textContent=K;},1200);});});"
               + "function stop(){document.querySelector('main').innerHTML='<p class=\"msg\"></p>';document.querySelector('.msg').textContent=S;clearInterval(T);}"
               + "var T=setInterval(function(){fetch(location.pathname.replace(/\\/$/,'')+'/v',{cache:'no-store'}).then(function(r){return r.text();}).then(function(x){"
               + "F=0;var l=document.getElementById('live');if(l)l.classList.remove('off');"
               + "if(x==='stopped'||x==='gone')stop();else if(x!==V&&x!=='unavailable')location.reload();"
               + "else if(x==='unavailable'&&l)l.classList.add('off');}).catch(function(){var l=document.getElementById('live');if(l)l.classList.add('off');if(++F>=5)stop();});},3000);";
    }

    private string LogoHtml() =>
        _logoUrl is null
            ? string.Empty
            : "<img class=\"logo\" src=\"" + WebUtility.HtmlEncode(_logoUrl) + "\" width=\"24\" height=\"24\" alt=\"\">";

    private SharedPageResult Message(SharedPageStatus status, string key) =>
        new(status, Wrap(Loc.T(key), "<p class=\"msg\">" + WebUtility.HtmlEncode(Loc.T(key)) + "</p>", version: null), null);

    private MarkdownHtmlRenderer.DocumentLinkRewrite RewriteLink(string? fromPath, string href, string workspace)
    {
        var target = DocumentLinkResolver.Resolve(fromPath, href);
        if (target is null)
        {
            return new(null); // not a usable link to a document
        }

        return _links.FindForDocument(workspace, target.Path) is { } shared
            ? new("/s/" + shared.Token)
            : new(null); // not shared: only the text of the link remains, nothing about the target
    }

    [GeneratedRegex(@"\{\{\s*[\p{L}_][\p{L}\p{N}_\-]*\s*\}\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex("(<[^>]*>)")]
    private static partial Regex TagPattern();

    // Only text between tags is touched, so attribute values are never changed.
    private static string MarkPlaceholders(string html) =>
        string.Concat(TagPattern().Split(html).Select(part =>
            part.StartsWith('<') ? part : PlaceholderPattern().Replace(part, m => "<mark class=\"ph\">" + m.Value + "</mark>")));

    // The renderer writes code blocks only as this exact pair (document text is encoded, raw HTML is off).
    private static string AddCopyButtons(string html) =>
        html.Replace("<pre><code>", "<div class=\"blk\"><button class=\"cp\">" + WebUtility.HtmlEncode(Loc.T("share.copy")) + "</button><pre><code>")
            .Replace("</code></pre>", "</code></pre></div>");
}
