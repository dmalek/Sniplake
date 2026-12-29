using System.Net;
using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Sniplake.Core.Markdown;

/// <summary>How a piece of the text is shown when the authors are shown: the colour of its edge, the tooltip and the version to open on a click.</summary>
/// <param name="Color">A colour as <c>#rrggbb</c>.</param>
/// <param name="AuthorKey">What the legend toggles by (<see cref="AuthorshipOwner.AuthorKey"/>).</param>
public sealed record BlockMark(string Color, string Tip, string AuthorKey, string? VersionId);

/// <summary>The texts of the icons of the block-editing page (tooltips); they are localized by the host.</summary>
public sealed record BlockEditLabels(string Edit, string Delete, string Add);

/// <summary>A deleted block shown (struck through, faded) at the place it used to be.</summary>
/// <param name="Markdown">What the block said.</param>
/// <param name="AfterIndex">The piece of the text (see <see cref="MarkdownBlockSplitter"/>) it followed; -1 when it stood at the start.</param>
/// <param name="VersionId">The version that deleted it, to open on a click; null when that is not a saved version.</param>
public sealed record GhostMark(string Markdown, int AfterIndex, string Tip, string? VersionId);

/// <summary>
/// Turns Markdown into HTML for the preview. Raw HTML in the Markdown is not passed through, and links and
/// images are limited to http, https and mailto (plus in-page anchors), so a document cannot run script or open files.
/// </summary>
public sealed class MarkdownHtmlRenderer
{
    internal const string Css = """
        body { font-family: 'Segoe UI', Arial, sans-serif; font-size: 14px; line-height: 1.5; color: #222; background: #fff; margin: 12px 16px; }
        h1, h2, h3 { font-weight: 600; margin: 1em 0 .4em; } h1 { font-size: 1.6em; border-bottom: 1px solid #ddd; padding-bottom: .2em; }
        h2 { font-size: 1.35em; } h3 { font-size: 1.15em; }
        pre { background: #f6f8fa; border: 1px solid #e1e4e8; padding: 8px 10px; overflow: auto; }
        pre.mermaid { background: transparent; border: 0; text-align: center; font-family: 'Segoe UI', Arial, sans-serif; }
        pre, code { font-family: Consolas, 'Courier New', monospace; font-size: 13px; }
        code { background: #f0f0f0; padding: 1px 4px; } pre code { background: transparent; padding: 0; }
        blockquote { margin: .6em 0; padding: 0 12px; color: #555; border-left: 4px solid #ddd; }
        table { border-collapse: collapse; margin: .6em 0; } th, td { border: 1px solid #ccc; padding: 4px 10px; }
        th { background: #f0f0f0; } a { color: #0b61c4; } img { max-width: 100%; } hr { border: 0; border-top: 1px solid #ddd; }
        @media print { body { margin: 0; } pre { white-space: pre-wrap; word-wrap: break-word; } pre, table, blockquote, img { break-inside: avoid; } }
        """ + AiNoteMarkers.Css;

    // Overrides appended after the light CSS for the dark theme.
    internal const string DarkCss = """
        body { color: #e6e6e6; background: #1e1e1e; }
        h1 { border-bottom-color: #444; }
        pre { background: #2a2a2a; border-color: #444; }
        code { background: #333; }
        blockquote { color: #aaa; border-left-color: #555; }
        th, td { border-color: #555; } th { background: #333; }
        a { color: #6cb2ff; } hr { border-top-color: #444; }
        """ + AiNoteMarkers.DarkCss;

    // The dark theme of the app itself (Styles/Theme.axaml): the preview has the colours of the editor next to it, the dark blue of the panes,
    // not the grey of DarkCss, which the shared pages keep. Appended after DarkCss.
    internal const string AppDarkCss = """
        body { color: #E4E9F2; background: #171C28; }
        h1 { border-bottom-color: #262E3E; }
        pre { background: #1F2638; border-color: #262E3E; }
        code { background: #262E3E; }
        blockquote { color: #9AA5BA; border-left-color: #3A4560; }
        th, td { border-color: #262E3E; } th { background: #1F2638; }
        a { color: #6FA0FF; } hr { border-top-color: #262E3E; }
        """;

    /// <summary>Called for each fenced code block; returns HTML for the code (already escaped) or null for plain text.</summary>
    public delegate string? CodeHighlighter(string language, string code);

    // The same pipeline that cuts the text into the pieces the marks belong to.
    private static readonly MarkdownPipeline Pipeline = MarkdownBlockSplitter.Pipeline;

    private readonly CodeHighlighter? _highlighter;

    public MarkdownHtmlRenderer(CodeHighlighter? highlighter = null)
    {
        _highlighter = highlighter;
    }

    /// <summary>What a link to another document becomes when the content is shown outside the app.</summary>
    /// <param name="Url">Where the link goes; null makes it an inert text without any target.</param>
    /// <param name="Label">Replaces the visible text of the link when set.</param>
    public readonly record struct DocumentLinkRewrite(string? Url, string? Label = null);

    /// <summary>HTML for the content only (no page around it).</summary>
    /// <param name="markdown">The Markdown to render.</param>
    /// <param name="documentLinkRewriter">When given, called with the href of every link to another document and decides what
    /// the link becomes; without it such links stay as written.</param>
    /// <param name="marks">The author marks of the pieces of the text (see <see cref="MarkdownBlockSplitter"/>); ignored when their
    /// number is not that of the pieces.</param>
    /// <param name="ghosts">Deleted blocks to show among the marked ones; used only together with <paramref name="marks"/>.</param>
    /// <param name="editableBlocks">Every piece of the text (see <see cref="MarkdownBlockSplitter"/>) gets its number
    /// (<c>data-i</c>) and the class <c>be</c>, which the block-editing page works on; ignored when marks are given.</param>
    public string RenderBody(string markdown, Func<string, DocumentLinkRewrite>? documentLinkRewriter = null, IReadOnlyList<BlockMark>? marks = null,
        IReadOnlyList<GhostMark>? ghosts = null, bool editableBlocks = false)
    {
        var document = Markdig.Markdown.Parse(markdown, Pipeline);
        if (marks is { Count: > 0 })
        {
            var units = MarkdownBlockSplitter.Units(document, markdown);
            if (ApplyMarks(units, marks) && ghosts is { Count: > 0 })
            {
                InsertGhosts(document, units, ghosts);
            }
        }
        else if (editableBlocks)
        {
            ApplyBlockNumbers(MarkdownBlockSplitter.Units(document, markdown));
        }

        AiNoteMarkers.Apply(document);

        NeutralizeUnsafeLinks(document); // after the ghosts came in: their links are checked too

        if (documentLinkRewriter is not null)
        {
            RewriteDocumentLinks(document, documentLinkRewriter);
        }

        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.ObjectRenderers.Replace<CodeBlockRenderer>(new HighlightingCodeBlockRenderer(_highlighter));
        renderer.Render(document);
        return writer.ToString();
    }

    /// <summary>Id of the element that holds the text on the block-editing page; its content can be replaced without loading the page again.</summary>
    public const string BlockContainerId = "bc";

    /// <summary>The HTML to put into the element <see cref="BlockContainerId"/> of a block-editing page (the pieces numbered as on that page).</summary>
    public string RenderEditableBody(string markdown) => RenderBody(markdown, editableBlocks: true);

    /// <summary>A complete HTML page with styling, ready to show in a browser control.</summary>
    /// <param name="mermaidScriptUrl">Address of Mermaid.js. When given and the document has a <c>mermaid</c> block, the
    /// page loads it and draws the diagrams; otherwise the block stays plain code.</param>
    /// <param name="marks">Author marks for the pieces of the text; the page then shows them and reports a click on a marked block.</param>
    /// <param name="blockEdit">When given (and there are no marks), the page lets the pieces of the text be edited: an icon to edit
    /// and one to delete beside the piece under the pointer, and a line with a plus between two pieces; each reports a message
    /// to the host (see <see cref="BlockMessagePrefix"/>).</param>
    public string RenderPage(string markdown, bool dark = false, bool interactiveTasks = false, string? mermaidScriptUrl = null,
        IReadOnlyList<BlockMark>? marks = null, IReadOnlyList<GhostMark>? ghosts = null, BlockEditLabels? blockEdit = null,
        MarkdownTheme theme = MarkdownTheme.Default)
    {
        var marked = marks is { Count: > 0 };
        var editing = blockEdit is not null && !marked;
        var body = RenderBody(markdown, marks: marks, ghosts: ghosts, editableBlocks: editing);
        var hasDiagrams = mermaidScriptUrl is not null && body.Contains(MermaidMarker, StringComparison.Ordinal);
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><style>" + Css + MarkdownThemeCss.For(theme, false) +
               (dark ? DarkCss + AppDarkCss + MarkdownThemeCss.For(theme, true) : string.Empty) +
               (marked ? AuthorshipCss : string.Empty) +
               "</style></head><body>" +
               "<div id=\"" + BlockContainerId + "\">" + (interactiveTasks ? MakeTasksInteractive(body) : body) + "</div>" + (interactiveTasks ? TaskScript : string.Empty) +
               (marked ? AuthorshipScript : string.Empty) + (editing ? "<script>" + BlockEditScript(blockEdit!) + "</script>" : string.Empty) +
               (hasDiagrams ? MermaidScripts(mermaidScriptUrl!, dark) : string.Empty) +
               "</body></html>";
    }

    /// <summary>
    /// A page for a file that is opened outside the app (light, no host messages). When the document has a Mermaid diagram and
    /// <paramref name="mermaidScriptSource"/> is given, the script is written into the page, so the file stays self-contained.
    /// </summary>
    public string RenderExportPage(string title, string markdown, string? mermaidScriptSource = null, MarkdownTheme theme = MarkdownTheme.Default)
    {
        var body = RenderBody(markdown);
        var diagrams = mermaidScriptSource is not null && body.Contains(MermaidMarker, StringComparison.Ordinal)
            // "</script" inside the script would end its tag early.
            ? "<script>" + mermaidScriptSource.Replace("</script", "<\\/script", StringComparison.OrdinalIgnoreCase) +
              "</script><script>mermaid.initialize({startOnLoad:true,securityLevel:'strict',theme:'default'});</script>"
            : string.Empty;
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>" +
               Css + MarkdownThemeCss.For(theme, false) + "</style></head><body>" + body + diagrams + "</body></html>";
    }

    /// <summary>Prefix of the message a click on a marked block posts to the host: <c>au:&lt;version id&gt;</c>.</summary>
    public const string VersionMessagePrefix = "au:";

    // A coloured edge on the left of each marked block; `off` dims what the legend switched off. The edge of a list item is a border, because
    // the bullet of the list stands right outside the item. Only values made by BlockMark (a colour, the encoded texts) reach the attributes.
    private const string AuthorshipCss = """
        .au { box-shadow: -4px 0 0 var(--au); cursor: pointer; transition: opacity .15s; }
        li.au { box-shadow: none; border-left: 4px solid var(--au); padding-left: 6px; margin-left: -10px; }
        .au:hover { background: rgba(128, 128, 128, .12); }
        .au.ghost { --au: #d64545; opacity: .6; text-decoration: line-through; } .au.off { opacity: .2; }
        """;

    private const string AuthorshipScript =
        "<script>document.addEventListener('click',function(e){if(e.target.closest('a'))return;var b=e.target.closest('.au');" +
        "if(!b||!b.dataset.v)return;var m='" + VersionMessagePrefix + "'+b.dataset.v;" +
        "if(window.invokeCSharpAction){window.invokeCSharpAction(m);}else if(window.chrome&&window.chrome.webview){window.chrome.webview.postMessage(m);}});</script>";

    /// <summary>
    /// Prefix of the messages of the block-editing page: <c>be:e:N</c> (edit piece N), <c>be:d:N</c> (delete it) and <c>be:a:N</c>
    /// (add a piece after piece N; -1 is before the first; it also carries the place of the click: <c>be:a:N:x:y</c>) and <c>be:n:N</c>
    /// (Insert key: a new empty piece after piece N) and <c>be:p:0</c>
    /// (Ctrl+V: the app writes the clipboard text after the last piece) and <c>be:c:N:x:y:text</c> (a right click on piece N; -1 in an empty
    /// document; <c>text</c> is the selected text, URI-encoded). N is the number of the piece in <see cref="MarkdownBlockSplitter"/>.
    /// </summary>
    public const string BlockMessagePrefix = "be:";

    // The edge icons of the piece under the pointer and the plus line between two pieces are drawn by the script (one set of
    // elements, moved to where the pointer is). The pieces keep their own layout.
    private const string BlockEditCss = """
        #bebar { position: absolute; display: none; gap: 2px; z-index: 10; padding: 2px; border-radius: 6px; background: #3b82f6; box-shadow: 0 1px 4px rgba(0,0,0,.3); }
        #bebar button { width: 26px; height: 26px; border: 0; border-radius: 4px; background: transparent; cursor: pointer; padding: 3px; fill: #fff; color: #fff; }
        #bebar button:hover { background: rgba(255,255,255,.25); } #bebar button svg { width: 20px; height: 20px; display: block; }
        #beplus { position: absolute; display: none; height: 20px; z-index: 9; opacity: .85; pointer-events: none; }
        #beplus:before { content: ''; position: absolute; left: 24px; right: 0; top: 9px; border-top: 2px solid #3b82f6; }
        #beplus span { pointer-events: auto; cursor: pointer; position: absolute; left: 0; top: 0; width: 20px; height: 20px; border-radius: 10px; background: #3b82f6; color: #fff; text-align: center; line-height: 19px; font-weight: 700; }
        .be.behot { background: rgba(128,128,128,.10); }
        """;

    /// <summary>
    /// The JavaScript (without a script tag) that switches block editing on in a page that is open: it adds the styles and the icons and
    /// listens to the pointer. <c>window.__be.off()</c> switches it off again. The text must have been rendered with the numbers of its
    /// pieces (<see cref="RenderEditableBody"/>).
    /// </summary>
    public static string BlockEditScript(BlockEditLabels labels)
    {
        var edit = System.Text.Json.JsonSerializer.Serialize(labels.Edit);
        var delete = System.Text.Json.JsonSerializer.Serialize(labels.Delete);
        var add = System.Text.Json.JsonSerializer.Serialize(labels.Add);
        return "(function(){if(window.__be)return;var P='" + BlockMessagePrefix + "';" +
            "var st=document.createElement('style');st.id='bestyle';st.textContent=" + System.Text.Json.JsonSerializer.Serialize(BlockEditCss) + ";document.head.appendChild(st);" +
            "function post(m){if(window.invokeCSharpAction){window.invokeCSharpAction(m);}else if(window.chrome&&window.chrome.webview){window.chrome.webview.postMessage(m);}}" +
            "var bar=document.createElement('div');bar.id='bebar';" +
            "bar.innerHTML='<button data-a=\"e\"><svg viewBox=\"0 0 24 24\"><path d=\"M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04a1 1 0 0 0 0-1.41l-2.34-2.34a1 1 0 0 0-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z\"/></svg></button>" +
            "<button data-a=\"d\"><svg viewBox=\"0 0 24 24\"><path d=\"M6 19a2 2 0 0 0 2 2h8a2 2 0 0 0 2-2V7H6v12zM19 4h-3.5l-1-1h-5l-1 1H5v2h14V4z\"/></svg></button>';" +
            "bar.firstChild.title=" + edit + ";bar.lastChild.title=" + delete + ";" +
            "var plus=document.createElement('div');plus.id='beplus';plus.innerHTML='<span>+</span>';plus.title=" + add + ";" +
            "document.body.appendChild(bar);document.body.appendChild(plus);var cur=null,gapAfter=null,hot=null;" +
            "bar.addEventListener('click',function(e){var b=e.target.closest('button');if(b&&cur!==null){post(P+b.dataset.a+':'+cur);}});" +
            "plus.firstChild.addEventListener('click',function(e){if(gapAfter!==null){post(P+'a:'+gapAfter+':'+Math.round(e.clientX)+':'+Math.round(e.clientY));}});" +
            "function hide(){bar.style.display='none';plus.style.display='none';cur=null;gapAfter=null;if(hot){hot.classList.remove('behot');hot=null;}}" +
            "document.addEventListener('mouseleave',hide);" +
            "var mm=function(ev){var els=Array.prototype.slice.call(document.querySelectorAll('.be'));if(!els.length){" +
            "var r0=document.body.getBoundingClientRect();if(!r0)return;}" +
            "var sx=window.scrollX,sy=window.scrollY,x=ev.clientX,y=ev.clientY,rects=els.map(function(e){return e.getBoundingClientRect();});" +
            // the piece under the pointer: the innermost one (the last in the document order that holds the point)
            "var under=-1;for(var i=0;i<els.length;i++){var r=rects[i];if(x>=r.left-30&&x<=r.right&&y>=r.top&&y<=r.bottom){under=i;}}" +
            "if(under>=0){var e1=els[under],r1=rects[under];cur=e1.dataset.i;bar.style.display='flex';" +
            "bar.style.top=(r1.top+sy)+'px';bar.style.left=Math.max(r1.right+sx-bar.offsetWidth,sx)+'px';" +
            "if(hot!==e1){if(hot)hot.classList.remove('behot');e1.classList.add('behot');hot=e1;}}" +
            "else{bar.style.display='none';cur=null;if(hot){hot.classList.remove('behot');hot=null;}}" +
            // the boundaries between the pieces (before the first one, between two, after the last one)
            "var best=null,bd=10;function consider(by,after){var d=Math.abs(y-by);if(d<=bd){bd=d;best={y:by,after:after};}}" +
            "if(els.length){consider(rects[0].top,-1);for(var j=0;j<els.length;j++){var nb=j+1<els.length?(rects[j].bottom+rects[j+1].top)/2:rects[j].bottom;" +
            "consider(nb,els[j].dataset.i);}}else{consider(y,-1);}" +
            "if(best){gapAfter=best.after;plus.style.display='block';plus.style.top=(best.y+sy-10)+'px';" +
            "var left=els.length?Math.min.apply(null,rects.map(function(r){return r.left;}))+sx:sx+8;var right=els.length?Math.max.apply(null,rects.map(function(r){return r.right;}))+sx:sx+400;" +
            "plus.style.left=Math.max(left-24,sx)+'px';plus.style.width=(right-left+24)+'px';}else{plus.style.display='none';gapAfter=null;}};document.addEventListener('mousemove',mm);" +
            // Ctrl+V (Cmd+V) on the page: the app reads the clipboard and writes it after the last piece ("be:p:0").
            // pick(e2): the piece becomes the chosen one: the page scrolls to it, the icons and the blue line of the "+" (where Insert writes) go to it.
            "var pick=function(e2){var els=Array.prototype.slice.call(document.querySelectorAll('.be'));var r2=e2.getBoundingClientRect();cur=e2.dataset.i;" +
            "if(r2.top<0||r2.bottom>window.innerHeight){e2.scrollIntoView({block:'nearest'});r2=e2.getBoundingClientRect();}" +
            "bar.style.display='flex';bar.style.top=(r2.top+window.scrollY)+'px';bar.style.left=Math.max(r2.right+window.scrollX-bar.offsetWidth,window.scrollX)+'px';" +
            "if(hot!==e2){if(hot)hot.classList.remove('behot');e2.classList.add('behot');hot=e2;}" +
            "var rs=els.map(function(e){return e.getBoundingClientRect();});gapAfter=cur;plus.style.display='block';plus.style.top=(r2.bottom+window.scrollY-10)+'px';" +
            "var lf=Math.min.apply(null,rs.map(function(r){return r.left;}))+window.scrollX,rt=Math.max.apply(null,rs.map(function(r){return r.right;}))+window.scrollX;" +
            "plus.style.left=Math.max(lf-24,window.scrollX)+'px';plus.style.width=(rt-lf+24)+'px';};" +
            // select(i): the piece with this number (the nearest one when it is gone) is chosen again, e.g. after a dialog was closed or the text was replaced.
            "var sel=function(i){var els=Array.prototype.slice.call(document.querySelectorAll('.be'));if(!els.length||i===null||i===undefined){return false;}" +
            "var f=null;for(var k=0;k<els.length;k++){if(els[k].dataset.i===String(i)){f=els[k];break;}}if(!f){f=els[Math.max(0,Math.min(els.length-1,parseInt(i,10)||0))];}pick(f);return true;};" +
            // Up/Down move the selection from piece to piece (the one under the pointer when nothing was chosen yet), Enter edits the chosen piece
            // ("be:e:N"), Insert asks for a new empty piece after it ("be:n:N"; -1 in an empty document).
            "var kd=function(ev){if((ev.ctrlKey||ev.metaKey)&&!ev.altKey&&!ev.shiftKey&&(ev.key==='v'||ev.key==='V')){ev.preventDefault();post(P+'p:0');return;}" +
            "if(ev.ctrlKey||ev.metaKey||ev.altKey||ev.shiftKey)return;var els=Array.prototype.slice.call(document.querySelectorAll('.be'));" +
            "if(ev.key==='Insert'){ev.preventDefault();post(P+'n:'+(cur!==null?cur:(els.length?els[els.length-1].dataset.i:'-1')));return;}" +
            "if(!els.length)return;var at=-1;for(var k=0;k<els.length;k++){if(els[k].dataset.i===cur){at=k;break;}}" +
            "if(ev.key==='Enter'){if(at>=0){ev.preventDefault();post(P+'e:'+cur);}return;}" +
            "if(ev.key!=='ArrowDown'&&ev.key!=='ArrowUp')return;ev.preventDefault();" +
            "var to=at<0?(ev.key==='ArrowDown'?0:els.length-1):Math.max(0,Math.min(els.length-1,at+(ev.key==='ArrowDown'?1:-1)));" +
            "pick(els[to]);};document.addEventListener('keydown',kd);" +
            // A right click on a piece asks for its menu ("be:c:N:x:y:<selected text, URI-encoded>"); in an empty document the menu has only the adding items (N = -1).
            "var cm=function(ev){ev.preventDefault();var n=document.querySelectorAll('.be').length;if(n){mm(ev);}else{cur='-1';}" +
            "if(cur===null)return;var s=window.getSelection?String(window.getSelection()):'';" +
            "post(P+'c:'+cur+':'+Math.round(ev.clientX)+':'+Math.round(ev.clientY)+':'+encodeURIComponent(s));};document.addEventListener('contextmenu',cm);" +
            "window.__be={select:function(i){return sel(i);},reselect:function(){if(!sel(cur)){bar.style.display='none';}},off:function(){document.removeEventListener('mousemove',mm);document.removeEventListener('mouseleave',hide);document.removeEventListener('keydown',kd);document.removeEventListener('contextmenu',cm);hide();bar.remove();plus.remove();" +
            "var s=document.getElementById('bestyle');if(s){s.remove();}window.__be=null;}};" +
            "})();";
    }

    private static void ApplyBlockNumbers(IReadOnlyList<MarkdownUnit> units)
    {
        for (var i = 0; i < units.Count; i++)
        {
            var attributes = units[i].Block.GetAttributes();
            attributes.AddClass("be");
            attributes.AddProperty("data-i", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private static bool ApplyMarks(IReadOnlyList<MarkdownUnit> units, IReadOnlyList<BlockMark> marks)
    {
        if (units.Count != marks.Count)
        {
            return false; // the marks were made for another text
        }

        for (var i = 0; i < units.Count; i++)
        {
            var attributes = units[i].Block.GetAttributes();
            attributes.AddClass("au");
            attributes.AddProperty("style", "--au:" + marks[i].Color);
            attributes.AddProperty("title", marks[i].Tip);
            attributes.AddProperty("data-ak", marks[i].AuthorKey);
            if (marks[i].VersionId is { } version)
            {
                attributes.AddProperty("data-v", version);
            }
        }

        return true;
    }

    // A deleted block is parsed on its own and its blocks are put into the document after the piece it followed (a deleted list item
    // into the same list); they carry the class "ghost", which the page styles.
    private static void InsertGhosts(MarkdownDocument document, IReadOnlyList<MarkdownUnit> units, IReadOnlyList<GhostMark> ghosts)
    {
        var lastAfter = new Dictionary<int, Block>(); // the block put in last after a piece, so ghosts keep their order
        foreach (var ghost in ghosts)
        {
            var parsed = Markdig.Markdown.Parse(ghost.Markdown, Pipeline);
            var pieces = parsed.Where(b => b is not LinkReferenceDefinitionGroup and not FootnoteGroup).ToList();
            foreach (var piece in pieces)
            {
                parsed.Remove(piece);
            }

            if (pieces.Count == 0)
            {
                continue;
            }

            var after = lastAfter.TryGetValue(ghost.AfterIndex, out var last) ? last
                : ghost.AfterIndex >= 0 && ghost.AfterIndex < units.Count ? units[ghost.AfterIndex].Block : null;

            List<Block> inserted;
            if (after is ListItemBlock && after.Parent is ListBlock list && pieces is [ListBlock ghostList])
            {
                inserted = ghostList.OfType<ListItemBlock>().Cast<Block>().ToList();
                foreach (var item in inserted)
                {
                    ghostList.Remove(item);
                }

                var at = list.IndexOf(after) + 1;
                foreach (var item in inserted)
                {
                    list.Insert(at++, item);
                }
            }
            else
            {
                var top = after;
                while (top?.Parent is { } parent && parent is not MarkdownDocument)
                {
                    top = parent;
                }

                inserted = pieces;
                var at = top is null ? 0 : document.IndexOf(top) + 1;
                foreach (var piece in inserted)
                {
                    document.Insert(at++, piece);
                }
            }

            foreach (var block in inserted)
            {
                var attributes = block.GetAttributes();
                attributes.AddClass("au");
                attributes.AddClass("ghost");
                attributes.AddProperty("title", ghost.Tip);
                attributes.AddProperty("data-ak", "deleted");
                if (ghost.VersionId is { } version)
                {
                    attributes.AddProperty("data-v", version);
                }
            }

            if (inserted.Count > 0)
            {
                lastAfter[ghost.AfterIndex] = inserted[^1];
            }
        }
    }

    /// <summary>Prefix of the message a clicked checkbox posts to the host: <c>task:N</c> (N is the checkbox index).</summary>
    public const string TaskMessagePrefix = "task:";

    private const string TaskScript =
        "<script>function t(i){window.chrome.webview.postMessage('" + TaskMessagePrefix + "'+i);}</script>";

    // Only this renderer writes this string: document text is HTML-encoded and raw HTML is disabled.
    private const string MermaidMarker = "<pre class=\"mermaid\">";

    // 'strict' keeps Mermaid from running HTML or script found in a diagram.
    private static string MermaidScripts(string scriptUrl, bool dark) =>
        MermaidScripts(scriptUrl, dark ? "'dark'" : "'default'");

    // themeExpression is JavaScript, so a page can pick the theme in the browser (e.g. from the color scheme).
    private static string MermaidScripts(string scriptUrl, string themeExpression) =>
        "<script src=\"" + WebUtility.HtmlEncode(scriptUrl) + "\"></script><script>mermaid.initialize({startOnLoad:true," +
        "securityLevel:'strict',theme:" + themeExpression + "});</script>";

    /// <summary>
    /// The script that draws the Mermaid blocks found in <paramref name="bodyHtml"/> (from <see cref="RenderBody"/>);
    /// empty when there is none or the script address is null.
    /// </summary>
    /// <param name="mermaidThemeExpression">JavaScript expression that gives the Mermaid theme name.</param>
    public static string DiagramScripts(string bodyHtml, string? mermaidScriptUrl, string mermaidThemeExpression) =>
        (mermaidScriptUrl is not null && bodyHtml.Contains(MermaidMarker, StringComparison.Ordinal)
            ? MermaidScripts(mermaidScriptUrl, mermaidThemeExpression) : string.Empty);

    // The renderer writes every task checkbox as a disabled input; number them and let a click report its index.
    // Document text is HTML-encoded (raw HTML is disabled), so this string cannot appear in it.
    private static string MakeTasksInteractive(string html)
    {
        const string disabled = "<input disabled=\"disabled\" type=\"checkbox\"";
        var parts = html.Split(disabled);
        var result = new System.Text.StringBuilder(parts[0]);
        for (var i = 1; i < parts.Length; i++)
        {
            result.Append("<input type=\"checkbox\" style=\"cursor:pointer\" onclick=\"t(").Append(i - 1).Append(")\"")
                  .Append(parts[i]);
        }

        return result.ToString();
    }

    private static void NeutralizeUnsafeLinks(MarkdownDocument document)
    {
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (!IsSafeUrl(link.Url))
            {
                link.Url = "#";
            }
        }

        foreach (var autolink in document.Descendants<AutolinkInline>())
        {
            if (!IsSafeUrl(autolink.Url))
            {
                autolink.Url = "#";
            }
        }
    }

    private static void RewriteDocumentLinks(MarkdownDocument document, Func<string, DocumentLinkRewrite> rewriter)
    {
        foreach (var link in document.Descendants<LinkInline>().ToList())
        {
            if (link.IsImage || link.Url is not { } url || !IsRelativeDocumentLink(url))
            {
                continue;
            }

            var rewrite = rewriter(url);
            link.Title = null;
            link.Url = rewrite.Url ?? "#";
            if (rewrite.Url is null)
            {
                link.GetAttributes().AddClass("inert");
            }

            if (rewrite.Label is not null)
            {
                link.Clear();
                link.AppendChild(new LiteralInline(rewrite.Label));
            }
        }
    }

    private static bool IsSafeUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url[0] == '#')
        {
            return true;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
               ? uri.Scheme is "http" or "https" or "mailto"
               : IsRelativeDocumentLink(url);
    }

    // A link to another document ("../Plans/a.md"): no scheme, not rooted; the host opens the document on click.
    private static bool IsRelativeDocumentLink(string url)
    {
        var path = url.Split('#', '?')[0];
        return path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
               && !path.Contains(':') && !path.StartsWith('/') && !path.StartsWith('\\');
    }

    /// <summary>Writes code blocks as <c>pre/code</c>, coloring the code through the highlighter if there is one.</summary>
    private sealed class HighlightingCodeBlockRenderer(CodeHighlighter? highlighter) : HtmlObjectRenderer<CodeBlock>
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock block)
        {
            var code = block.Lines.ToString();
            var language = (block as FencedCodeBlock)?.Info?.Trim().Split(' ', '\t')[0] ?? string.Empty;
            OpenMark(renderer, block);

            if (language.Equals("mermaid", StringComparison.OrdinalIgnoreCase))
            {
                renderer.Write(MermaidMarker).Write(WebUtility.HtmlEncode(code)).Write("</pre>\n");
                CloseMark(renderer, block);
                return;
            }

            var html = language.Length > 0 ? highlighter?.Invoke(language, code) : null;
            renderer.Write("<pre><code>").Write(html ?? WebUtility.HtmlEncode(code)).Write("</code></pre>\n");
            CloseMark(renderer, block);
        }

        // A marked block is wrapped in a div that carries the mark (the pre of a diagram is rewritten by Mermaid).
        private static void OpenMark(HtmlRenderer renderer, CodeBlock block)
        {
            if (block.TryGetAttributes() is not null)
            {
                renderer.Write("<div").WriteAttributes(block).Write(">");
            }
        }

        private static void CloseMark(HtmlRenderer renderer, CodeBlock block)
        {
            if (block.TryGetAttributes() is not null)
            {
                renderer.Write("</div>\n");
            }
        }
    }
}
