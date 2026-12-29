using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Sniplake.Core.Markdown;

namespace Sniplake.Preview;

/// <summary>
/// Shows Markdown as the same HTML page the Windows app shows, in the web view of the platform. The page is drawn again shortly
/// after the text stops changing (so typing does not flicker), when the theme changes and when the control becomes visible.
/// </summary>
public sealed class MarkdownPreview : UserControl
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownPreview, string?>(nameof(Markdown));

    public static readonly StyledProperty<IReadOnlyList<BlockMark>?> MarksProperty =
        AvaloniaProperty.Register<MarkdownPreview, IReadOnlyList<BlockMark>?>(nameof(Marks));

    public static readonly StyledProperty<IReadOnlyList<GhostMark>?> GhostsProperty =
        AvaloniaProperty.Register<MarkdownPreview, IReadOnlyList<GhostMark>?>(nameof(Ghosts));

    public static readonly StyledProperty<IReadOnlyCollection<string>?> HiddenAuthorsProperty =
        AvaloniaProperty.Register<MarkdownPreview, IReadOnlyCollection<string>?>(nameof(HiddenAuthors));

    public static readonly StyledProperty<BlockEditLabels?> BlockEditProperty =
        AvaloniaProperty.Register<MarkdownPreview, BlockEditLabels?>(nameof(BlockEdit));

    private static MarkdownTheme _theme;

    /// <summary>How every preview looks (the setting of the user); changing it draws the open previews again.</summary>
    public static MarkdownTheme DocumentTheme
    {
        get => _theme;
        set
        {
            if (_theme != value)
            {
                _theme = value;
                ThemeChanged?.Invoke(null, EventArgs.Empty);
            }
        }
    }

    private static event EventHandler? ThemeChanged;

    private readonly EventHandler _onThemeChanged;
    private readonly MarkdownHtmlRenderer _renderer = new();
    private readonly NativeWebView _browser = new();
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private string? _shown;
    private IReadOnlyList<BlockMark>? _shownMarks;
    private IReadOnlyList<GhostMark>? _shownGhosts;
    private BlockEditLabels? _shownBlockEdit;

    static MarkdownPreview()
    {
        MarkdownProperty.Changed.AddClassHandler<MarkdownPreview>((preview, _) => preview.Schedule());
        IsVisibleProperty.Changed.AddClassHandler<MarkdownPreview>((preview, _) => preview.Schedule());
        MarksProperty.Changed.AddClassHandler<MarkdownPreview>((preview, _) => preview.Schedule());
        GhostsProperty.Changed.AddClassHandler<MarkdownPreview>((preview, _) => preview.Schedule());
        BlockEditProperty.Changed.AddClassHandler<MarkdownPreview>((preview, _) => preview.Schedule());
        HiddenAuthorsProperty.Changed.AddClassHandler<MarkdownPreview>((preview, _) => preview.ApplyHiddenAuthors());
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeChanged += _onThemeChanged;
        _onThemeChanged(null, EventArgs.Empty); // it may have changed while the control was not in the window
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeChanged -= _onThemeChanged;
        base.OnDetachedFromVisualTree(e);
    }

    public MarkdownPreview()
    {
        _onThemeChanged = (_, _) =>
        {
            if (_shownTheme != DocumentTheme)
            {
                _shown = null; // the same text looks different in another look
                Schedule();
            }
        };
        Content = _browser;
        _browser.NavigationStarted += (_, e) =>
        {
            if (_ownNavigations == 0)
            {
                // Back (menu, Alt+Left, mouse button) or a link would replace the page with another one while the document stays the same.
                e.Cancel = true;
                return;
            }

            _ownNavigations--;
            _loading = true;
        };
        _browser.NavigationCompleted += (_, _) =>
        {
            _loading = false;
            RunPendingScroll();
            RestoreScroll();
            ApplyHiddenAuthors();
        };
        _browser.WebMessageReceived += (_, e) =>
        {
            // A click on a block of the authorship view: "au:<version id>".
            var message = e.Body;
            if (message is not null && message.StartsWith(MarkdownHtmlRenderer.VersionMessagePrefix, StringComparison.Ordinal))
            {
                BlockClicked?.Invoke(this, message[MarkdownHtmlRenderer.VersionMessagePrefix.Length..]);
            }
            else if (message is not null && message.StartsWith(MarkdownHtmlRenderer.BlockMessagePrefix, StringComparison.Ordinal))
            {
                // "be:<e|d|a>:<piece number>" from the block-editing page.
                var parts = message[MarkdownHtmlRenderer.BlockMessagePrefix.Length..].Split(':');
                if (parts.Length is 2 or 4 or 5 && parts[0] is "e" or "d" or "a" or "p" or "c" or "n" && int.TryParse(parts[1], out var index))
                {
                    var selection = parts.Length == 5 ? Uri.UnescapeDataString(parts[4]) : null;
                    var at = parts.Length >= 4
                        && double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                        && double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y)
                            ? new Point(x, y) : (Point?)null;
                    BlockActionRequested?.Invoke(this, new BlockActionEventArgs(parts[0][0], index, at, selection));
                }
            }
        };
        _delay.Tick += (_, _) =>
        {
            _delay.Stop();
            Render();
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            _shown = null; // the same text looks different in the other theme
            Schedule();
        };
    }

    /// <summary>The Markdown to show; null or empty shows an empty page.</summary>
    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    /// <summary>The authors of the blocks of <see cref="Markdown"/> (made for exactly that text); null shows the page plain.</summary>
    public IReadOnlyList<BlockMark>? Marks
    {
        get => GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    /// <summary>Deleted blocks to show among the marked ones; null shows none.</summary>
    public IReadOnlyList<GhostMark>? Ghosts
    {
        get => GetValue(GhostsProperty);
        set => SetValue(GhostsProperty, value);
    }

    /// <summary>The authors (<see cref="BlockMark.AuthorKey"/>) whose blocks are dimmed.</summary>
    public IReadOnlyCollection<string>? HiddenAuthors
    {
        get => GetValue(HiddenAuthorsProperty);
        set => SetValue(HiddenAuthorsProperty, value);
    }

    /// <summary>
    /// When set, the page lets the pieces of the text be edited (icons beside the piece under the pointer, a plus line between two
    /// pieces); null shows the page plain. Not used together with <see cref="Marks"/>.
    /// </summary>
    public BlockEditLabels? BlockEdit
    {
        get => GetValue(BlockEditProperty);
        set => SetValue(BlockEditProperty, value);
    }

    /// <summary>Raised when an icon of the block-editing page was clicked.</summary>
    public event EventHandler<BlockActionEventArgs>? BlockActionRequested;

    /// <summary>Raised with the version id of a block that was clicked.</summary>
    public event EventHandler<string>? BlockClicked;

    private async void ApplyHiddenAuthors()
    {
        if (_loading)
        {
            return; // the page applies them when it is loaded
        }

        var hidden = System.Text.Json.JsonSerializer.Serialize(HiddenAuthors ?? []);
        try
        {
            await _browser.InvokeScript(
                $"(function(){{var h={hidden};document.querySelectorAll('.au').forEach(function(e){{e.classList.toggle('off',h.indexOf(e.dataset.ak)>=0);}});}})()");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            // The page is not ready: it applies them once it is loaded.
        }
    }

    private int? _pendingHeading;

    /// <summary>
    /// Scrolls the page to the heading with this position among all the headings (0 is the first). A page that is not drawn yet
    /// scrolls once it is.
    /// </summary>
    public void ScrollToHeading(int index)
    {
        _pendingHeading = index;
        if (!_loading)
        {
            RunPendingScroll();
        }
    }

    private bool _loading;
    private int _ownNavigations; // drawings asked for whose navigation has not started yet

    private async void RunPendingScroll()
    {
        if (_pendingHeading is not { } index)
        {
            return;
        }

        _pendingHeading = null;
        try
        {
            await _browser.InvokeScript($"(function(){{var h=document.querySelectorAll('h1,h2,h3,h4,h5,h6')[{index}];if(h){{h.scrollIntoView();}}}})()");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            // The page is not ready: the scroll is only a convenience.
        }
    }

    private void Schedule()
    {
        _delay.Stop();
        if (IsEffectivelyVisible)
        {
            _delay.Start();
        }
        else
        {
            _wasHidden = true;
        }
    }

    // The page of a hidden preview cannot be patched reliably (its script may run nowhere), so after being hidden it is drawn again.
    private bool _wasHidden;

    private int _renderToken;
    private double? _scrollToRestore;

    private async void Render()
    {
        var markdown = Markdown ?? string.Empty;
        var marks = Marks;
        var ghosts = Ghosts;
        var blockEdit = BlockEdit;
        var key = (ActualThemeVariant == ThemeVariant.Dark ? "dark:" : "light:") + markdown;
        if (!IsEffectivelyVisible || (key == _shown && ReferenceEquals(marks, _shownMarks) && ReferenceEquals(ghosts, _shownGhosts)
                                    && ReferenceEquals(blockEdit, _shownBlockEdit)))
        {
            return; // nothing new to draw (e.g. the caret moved inside the same block)
        }

        // The reader stays where they are when the same text is drawn differently (editing by blocks switched on or off) and while the
        // text is edited by blocks: then it is replaced in the page that is open (it does not jump); when that is not possible the
        // page is drawn again and scrolled to where it was. Another document (other text, not edited by blocks) starts at the top.
        var editingBlocks = blockEdit is not null && _shownBlockEdit is not null;
        var keepPosition = !_loading && _shown is not null && (editingBlocks || key == _shown);
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        // Not after the preview was hidden: the script of a hidden page may run nowhere and still report "ok", leaving the old text.
        var patch = !_wasHidden && keepPosition && editingBlocks && marks is null && _shownMarks is null && ghosts is null && _shownGhosts is null && dark == _shownDark;
        // The same text with block editing switched on or off: the open page gets the numbered pieces and the icons (or loses them).
        var toggle = !_wasHidden && !_loading && _shown is not null && key == _shown && marks is null && _shownMarks is null && ghosts is null && _shownGhosts is null
                     && dark == _shownDark && (blockEdit is null) != (_shownBlockEdit is null);
        _wasHidden = false;
        _shownDark = dark;
        _shownTheme = DocumentTheme;
        _shown = key;
        _shownMarks = marks;
        _shownGhosts = ghosts;
        _shownBlockEdit = blockEdit;
        var token = ++_renderToken;

        if (toggle && await TryReplaceTextAsync(markdown, blockEdit is not null, blockEdit is not null ? MarkdownHtmlRenderer.BlockEditScript(blockEdit) : "window.__be&&window.__be.off();")
            && token == _renderToken)
        {
            return;
        }

        if (patch && await TryReplaceTextAsync(markdown, editable: true) && token == _renderToken)
        {
            return;
        }

        if (token != _renderToken)
        {
            return;
        }

        double? scroll = null;
        if (keepPosition)
        {
            scroll = await ReadScrollAsync();
            if (token != _renderToken)
            {
                return; // a newer drawing has been asked for meanwhile
            }
        }

        _scrollToRestore = scroll;
        var page = _renderer.RenderPage(markdown, ActualThemeVariant == ThemeVariant.Dark, mermaidScriptUrl: MermaidScriptServer.ScriptUrl, marks: marks, ghosts: ghosts, blockEdit: blockEdit, theme: DocumentTheme);
        // The menu of the browser (Back, Save as, Print...) has nothing to do with a document of Sniplake.
        page = page.Replace("</body>", "<script>document.addEventListener('contextmenu',function(e){e.preventDefault();});</script></body>", StringComparison.Ordinal);
        _ownNavigations++;
        _browser.NavigateToString(page);
    }

    private bool _shownDark;
    private MarkdownTheme _shownTheme;

    // The new text is built in a hidden box of the same width (a diagram needs a laid-out box to be drawn in), the diagrams that did not
    // change are taken from a cache of what was drawn, and only when everything is ready the text is replaced in one step ("the window
    // is locked while it is updated"): the reader sees no half-drawn page and the scroll position is put back at once. The script
    // answers "ok" at once; the replacing itself may wait for a diagram. A newer call makes an older one that is still waiting give up.
    private const string ReplaceTextScript = """
        (function(h){
        var c=document.getElementById('__ID__');if(!c)return 'no';
        var d=h.indexOf('class="mermaid"')>=0;if(d&&typeof mermaid==='undefined')return 'no';
        var t=(window.__bt=(window.__bt||0)+1);
        var buf=document.createElement('div');
        buf.style.cssText='position:absolute;visibility:hidden;left:0;top:0;width:'+c.clientWidth+'px';
        buf.innerHTML=h;document.body.appendChild(buf);
        var cache=window.__mc||(window.__mc={}),todo=[];
        [].slice.call(buf.querySelectorAll('.mermaid')).forEach(function(n){
          var s=n.textContent;n.dataset.src=s;
          if(cache[s]){n.innerHTML=cache[s];n.setAttribute('data-processed','true');}else{todo.push(n);}
        });
        function swap(){
          if(t!==window.__bt){buf.remove();return;}
          todo.forEach(function(n){cache[n.dataset.src]=n.innerHTML;});
          var y=window.scrollY,frag=document.createDocumentFragment();
          while(buf.firstChild){frag.appendChild(buf.firstChild);}
          buf.remove();c.replaceChildren(frag);window.scrollTo(0,y);
          var b=document.getElementById('bebar');if(b){b.style.display='none';}if(window.__be&&window.__be.reselect){window.__be.reselect();}
        }
        if(todo.length){var p=mermaid.run?mermaid.run({nodes:todo}):Promise.resolve(mermaid.init(undefined,todo));p.then(swap,swap);}else{swap();}
        __EXTRA__
        return 'ok';})(__HTML__)
        """;

    // Puts the new text into the page that is open. False when the page cannot take it (not drawn yet, or it holds a diagram
    // but Mermaid was not loaded with it): the page is then drawn again.
    private async Task<bool> TryReplaceTextAsync(string markdown, bool editable, string extraScript = "")
    {
        var body = editable ? _renderer.RenderEditableBody(markdown) : _renderer.RenderBody(markdown);
        var html = System.Text.Json.JsonSerializer.Serialize(body);
        var script = ReplaceTextScript.Replace("__ID__", MarkdownHtmlRenderer.BlockContainerId, StringComparison.Ordinal)
            .Replace("__EXTRA__", extraScript, StringComparison.Ordinal).Replace("__HTML__", html, StringComparison.Ordinal);
        try
        {
            return (await _browser.InvokeScript(script))?.Trim('"') == "ok";
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    /// <summary>Gives the page the keyboard focus and chooses the block with this number again (after a dialog was closed); the arrow keys go on from it.</summary>
    public async void SelectBlock(int index)
    {
        Focus();
        await Task.Delay(150); // the window that owned the dialog is activated a moment after the dialog closes; the focus is given after that
        WebViewKeyboardFocus.Give(_browser);
        try
        {
            await _browser.InvokeScript("window.__be&&window.__be.select(" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ");");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            // The selection is only a convenience.
        }
    }

    private async Task<double?> ReadScrollAsync()
    {
        try
        {
            var value = await _browser.InvokeScript("String(window.scrollY)");
            return double.TryParse(value?.Trim('"'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) ? y : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            return null; // the page is not ready: it is drawn from the top
        }
    }

    // The new page is scrolled to where the old one was; a diagram makes the page longer a moment later, so it is done again.
    private async void RestoreScroll()
    {
        if (_scrollToRestore is not { } y)
        {
            return;
        }

        _scrollToRestore = null;
        var script = "window.scrollTo(0," + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
        try
        {
            await _browser.InvokeScript(script);
            await Task.Delay(400);
            await _browser.InvokeScript(script);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            // The scroll is only a convenience.
        }
    }
}

/// <summary>What an icon of the block-editing page asked for: <c>e</c> edit, <c>d</c> delete or <c>a</c> add after the piece with this number (-1: before the first) or <c>c</c> the menu of the piece (right click); <c>At</c> is where the page was clicked (in the control's own coordinates), when it said so; <c>Selection</c> is the text selected on the page at a right click.</summary>
public sealed record BlockActionEventArgs(char Action, int Index, Point? At = null, string? Selection = null);
