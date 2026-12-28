using Sniplake.Core.Markdown.Editing;

namespace Sniplake.Core.Tests;

public class EditorAssistTests
{
    // ---- Completion detection ----------------------------------------------------------------------------------

    [Fact]
    public void Slash_at_line_start_is_detected_with_query()
    {
        var context = CompletionDetector.Detect("text\n/sq", 8);
        Assert.Equal(new CompletionContext(CompletionKind.Slash, 5, "sq"), context);
    }

    [Fact]
    public void Slash_in_the_middle_of_a_line_is_ignored() =>
        Assert.Null(CompletionDetector.Detect("a /b", 4));

    [Fact]
    public void Slash_inside_a_code_block_is_ignored() =>
        Assert.Null(CompletionDetector.Detect("```sql\n/x", 9));

    [Fact]
    public void Language_after_opening_fence_is_detected()
    {
        var context = CompletionDetector.Detect("```cs", 5);
        Assert.Equal(new CompletionContext(CompletionKind.FenceLanguage, 3, "cs"), context);
    }

    [Fact]
    public void Closing_fence_offers_no_language() =>
        Assert.Null(CompletionDetector.Detect("```sql\nx\n```", 12));

    [Fact]
    public void Document_link_contexts_are_detected()
    {
        Assert.Equal(new CompletionContext(CompletionKind.DocumentLinkTitle, 4, "Ab"), CompletionDetector.Detect("see [[Ab", 8));
        Assert.Equal(new CompletionContext(CompletionKind.DocumentLinkPath, 8, "x"), CompletionDetector.Detect("see [a](x", 9));
        Assert.Null(CompletionDetector.Detect("see [a](x) y", 12));
    }

    // ---- Slash menu / languages --------------------------------------------------------------------------------

    [Fact]
    public void Slash_query_with_language_puts_that_code_block_first()
    {
        var items = SlashMenu.Filter("sql");
        Assert.Equal("code-sql", items[0].Id);
    }

    [Fact]
    public void Slash_menu_without_query_has_no_language_blocks() =>
        Assert.DoesNotContain(SlashMenu.Filter(""), i => i.Language is not null);

    [Fact]
    public void Slash_heading_matches_all_six_levels() =>
        Assert.Equal(["h1", "h2", "h3", "h4", "h5", "h6"], SlashMenu.Filter("head").Select(i => i.Id));

    [Fact]
    public void Slash_applies_language_block_with_caret_inside()
    {
        var text = "a\n/sql";
        var context = CompletionDetector.Detect(text, text.Length)!;
        var edit = CompletionApplier.Slash(text, context, text.Length, SlashMenu.Filter("sql")[0]);
        Assert.Equal("a\n```sql\n\n```", edit.ApplyTo(text));
        Assert.Equal(9, edit.SelectionStart);
    }

    [Fact]
    public void Fence_language_closes_an_open_block()
    {
        var text = "```sq";
        var context = CompletionDetector.Detect(text, 5)!;
        var edit = CompletionApplier.FenceLanguage(text, context, 5, "sql");
        Assert.Equal("```sql\n\n```", edit.ApplyTo(text));
        Assert.Equal(7, edit.SelectionStart);
    }

    [Fact]
    public void Fence_language_does_not_add_a_second_closing_fence()
    {
        var text = "```s\nselect 1\n```";
        var context = CompletionDetector.Detect(text, 4)!;
        var edit = CompletionApplier.FenceLanguage(text, context, 4, "sql");
        Assert.Equal("```sql\nselect 1\n```", edit.ApplyTo(text));
    }

    [Fact]
    public void Document_link_title_becomes_markdown_link_with_relative_path()
    {
        var text = "see [[Ba]]";
        var context = CompletionDetector.Detect(text, 8)!;
        var edit = CompletionApplier.DocumentLink(text, context, 8, new LinkTarget("Backup", "sql/backup db.md"), "docs/howto.md");
        Assert.Equal("see [Backup](../sql/backup%20db.md)", edit.ApplyTo(text));
    }

    [Fact]
    public void Relative_path_stays_in_same_folder()
    {
        Assert.Equal("b.md", DocumentLinks.RelativePath("a/x.md", "a/b.md"));
        Assert.Equal("a/b.md", DocumentLinks.RelativePath(null, "a/b.md"));
    }

    // ---- Lists -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("- one", "- one\n- ")]
    [InlineData("  * one", "  * one\n  * ")]
    [InlineData("1. one", "1. one\n2. ")]
    [InlineData("- [x] one", "- [x] one\n- [ ] ")]
    public void Enter_continues_list(string text, string expected)
    {
        var edit = ListEditing.OnEnter(text, text.Length);
        Assert.Equal(expected, edit!.ApplyTo(text));
        Assert.Equal(expected.Length, edit.SelectionStart);
    }

    [Fact]
    public void Enter_on_empty_item_ends_list()
    {
        var text = "- one\n- ";
        Assert.Equal("- one\n", ListEditing.OnEnter(text, text.Length)!.ApplyTo(text));
    }

    [Fact]
    public void Enter_outside_list_or_in_code_is_left_alone()
    {
        Assert.Null(ListEditing.OnEnter("plain", 5));
        Assert.Null(ListEditing.OnEnter("```\n- a", 7));
        Assert.Null(ListEditing.OnEnter("- a", 1));
    }

    [Fact]
    public void Tab_indents_and_shift_tab_outdents_list_items()
    {
        var indented = ListEditing.Indent("- a", 3, 0, outdent: false)!;
        Assert.Equal("  - a", indented.ApplyTo("- a"));
        Assert.Equal(5, indented.SelectionStart);

        Assert.Equal("- a", ListEditing.Indent("  - a", 5, 0, outdent: true)!.ApplyTo("  - a"));
        Assert.Null(ListEditing.Indent("- a", 3, 0, outdent: true));
        Assert.Null(ListEditing.Indent("text", 4, 0, outdent: false));
    }

    [Fact]
    public void Tab_indents_every_selected_list_item()
    {
        var text = "- a\n- b";
        Assert.Equal("  - a\n  - b", ListEditing.Indent(text, 0, text.Length, outdent: false)!.ApplyTo(text));
    }

    // ---- Image, footnotes, reference links ---------------------------------------------------------------------

    private static (string Text, TextEdit Edit) Slash(string text, string id)
    {
        var context = CompletionDetector.Detect(text, text.Length)!;
        var item = SlashMenu.Filter(id).First(i => i.Id == id);
        var edit = CompletionApplier.Slash(text, context, text.Length, item);
        return (edit.ApplyTo(text), edit);
    }

    [Fact]
    public void Slash_image_puts_caret_in_alt_text()
    {
        var (result, edit) = Slash("/image", "image");
        Assert.Equal("![]()", result);
        Assert.Equal(2, edit.SelectionStart);
    }

    [Fact]
    public void Slash_footnote_adds_mark_and_definition_at_the_end()
    {
        var text = "Intro\n/footnote\nMore text\n";
        var context = CompletionDetector.Detect(text, 15)!;
        var item = SlashMenu.Filter("footnote").First(i => i.Id == "footnote");
        var edit = CompletionApplier.Slash(text, context, 15, item);
        var result = edit.ApplyTo(text);
        Assert.Equal("Intro\n[^1]\nMore text\n\n[^1]: ", result);
        Assert.Equal(result.Length, edit.SelectionStart);
    }

    [Fact]
    public void Slash_footnote_uses_next_number_and_keeps_definitions_together()
    {
        var text = "/footnote\nx\n\n[^1]: one\n[^4]: four";
        var context = CompletionDetector.Detect(text, 9)!;
        var item = SlashMenu.Filter("footnote").First(i => i.Id == "footnote");
        var result = CompletionApplier.Slash(text, context, 9, item).ApplyTo(text);
        Assert.Equal("[^5]\nx\n\n[^1]: one\n[^4]: four\n[^5]: ", result);
    }

    [Fact]
    public void Slash_reference_link_adds_definition_and_puts_caret_in_text()
    {
        var text = "/reflink";
        var context = CompletionDetector.Detect(text, text.Length)!;
        var item = SlashMenu.Filter("reflink").First(i => i.Id == "reflink");
        var edit = CompletionApplier.Slash(text, context, text.Length, item);
        Assert.Equal("[][1]\n\n[1]: ", edit.ApplyTo(text));
        Assert.Equal(1, edit.SelectionStart);
    }

    // ---- Quotes ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("> one", "> one\n> ")]
    [InlineData(">one", ">one\n> ")]
    [InlineData("> > one", "> > one\n> > ")]
    [InlineData("> - one", "> - one\n> - ")]
    public void Enter_continues_quote(string text, string expected)
    {
        var edit = ListEditing.OnEnter(text, text.Length);
        Assert.Equal(expected, edit!.ApplyTo(text));
        Assert.Equal(expected.Length, edit.SelectionStart);
    }

    [Theory]
    [InlineData("> one\n> ", "> one\n")]
    [InlineData("> > one\n> > ", "> > one\n> ")]
    [InlineData("> - one\n> - ", "> - one\n> ")]
    public void Enter_on_empty_quote_line_ends_one_level(string text, string expected) =>
        Assert.Equal(expected, ListEditing.OnEnter(text, text.Length)!.ApplyTo(text));

    [Fact]
    public void Tab_nests_quotes_and_shift_tab_keeps_the_last_level()
    {
        Assert.Equal("> > a", ListEditing.Indent("> a", 3, 0, outdent: false)!.ApplyTo("> a"));
        Assert.Equal("> a", ListEditing.Indent("> > a", 5, 0, outdent: true)!.ApplyTo("> > a"));
        Assert.Null(ListEditing.Indent("> a", 3, 0, outdent: true));
        Assert.Equal(">   - a", ListEditing.Indent("> - a", 5, 0, outdent: false)!.ApplyTo("> - a"));
    }

    // ---- Wrapping and pairs ------------------------------------------------------------------------------------

    [Fact]
    public void Typing_star_over_selection_wraps_and_twice_makes_bold()
    {
        var first = SelectionWrapping.WrapTyped("a word b", 2, 4, '*')!;
        var once = first.ApplyTo("a word b");
        Assert.Equal("a *word* b", once);
        Assert.Equal((3, 4), (first.SelectionStart, first.SelectionLength));

        var second = SelectionWrapping.WrapTyped(once, first.SelectionStart, first.SelectionLength, '*')!;
        Assert.Equal("a **word** b", second.ApplyTo(once));
    }

    [Fact]
    public void Typing_bracket_over_selection_makes_link_with_caret_in_parentheses()
    {
        var edit = SelectionWrapping.WrapTyped("a word", 2, 4, '[')!;
        Assert.Equal("a [word]()", edit.ApplyTo("a word"));
        Assert.Equal(9, edit.SelectionStart);
        Assert.Null(SelectionWrapping.WrapTyped("a word", 2, 0, '*'));
        Assert.Null(SelectionWrapping.WrapTyped("a word", 2, 4, 'x'));
    }

    [Fact]
    public void Bold_toggle_wraps_and_unwraps()
    {
        var wrapped = SelectionWrapping.Toggle("a word", 2, 4, "**");
        Assert.Equal("a **word**", wrapped.ApplyTo("a word"));
        var back = SelectionWrapping.Toggle("a **word**", wrapped.SelectionStart, wrapped.SelectionLength, "**");
        Assert.Equal("a word", back.ApplyTo("a **word**"));
        Assert.Equal("****", SelectionWrapping.Toggle("", 0, 0, "**").ApplyTo(""));
    }

    [Fact]
    public void Link_shortcut_handles_text_url_and_empty_selection()
    {
        Assert.Equal("[word]()", SelectionWrapping.Link("word", 0, 4).ApplyTo("word"));
        Assert.Equal("[](https://x.io)", SelectionWrapping.Link("https://x.io", 0, 12).ApplyTo("https://x.io"));
        Assert.Equal("[]()", SelectionWrapping.Link("", 0, 0).ApplyTo(""));
    }

    [Fact]
    public void Brackets_are_closed_and_typed_over()
    {
        var edit = BracketPairing.TypeChar("a ", 2, '(')!;
        Assert.Equal("a ()", edit.ApplyTo("a "));
        Assert.Equal(3, edit.SelectionStart);

        var over = BracketPairing.TypeChar("a ()", 3, ')')!;
        Assert.Equal(4, over.SelectionStart);
        Assert.Equal("a ()", over.ApplyTo("a ()"));
    }

    [Fact]
    public void Brackets_are_not_closed_before_text_and_fences_are_not_paired()
    {
        Assert.Null(BracketPairing.TypeChar("word", 0, '('));
        Assert.Null(BracketPairing.TypeChar("``", 2, '`'));
        Assert.Null(BracketPairing.TypeChar("don", 3, '`'));
    }
}

public class MarkdownInlineFormattingTests
{
    [Fact]
    public void Bold_wraps_the_selected_words() =>
        Assert.Equal("a **big** dog", MarkdownInlineFormatting.Toggle("a big dog", "big", InlineFormat.Bold));

    [Fact]
    public void Italic_and_strikethrough_use_their_markers()
    {
        Assert.Equal("a *big* dog", MarkdownInlineFormatting.Toggle("a big dog", "big", InlineFormat.Italic));
        Assert.Equal("a ~~big~~ dog", MarkdownInlineFormatting.Toggle("a big dog", "big", InlineFormat.Strikethrough));
    }

    [Fact]
    public void Toggling_again_takes_the_format_off() =>
        Assert.Equal("a big dog", MarkdownInlineFormatting.Toggle("a **big** dog", "big", InlineFormat.Bold));

    [Fact]
    public void Italic_inside_bold_is_added_not_mistaken_for_bold() =>
        Assert.Equal("***big***", MarkdownInlineFormatting.Toggle("**big**", "big", InlineFormat.Italic));

    [Fact]
    public void A_selection_found_twice_changes_nothing()
    {
        Assert.Null(MarkdownInlineFormatting.Toggle("big big", "big", InlineFormat.Bold));
        Assert.False(MarkdownInlineFormatting.CanFormat("big big", "big"));
    }

    [Fact]
    public void A_selection_that_is_not_there_changes_nothing() =>
        Assert.Null(MarkdownInlineFormatting.Toggle("a dog", "cat", InlineFormat.Bold));

    [Fact]
    public void A_line_break_in_the_source_matches_a_space_in_the_selection() =>
        Assert.Equal("a **big\ndog**", MarkdownInlineFormatting.Toggle("a big\ndog", "big dog", InlineFormat.Bold));

    [Fact]
    public void Trailing_white_space_of_the_selection_is_ignored() =>
        Assert.Equal("a **big** dog", MarkdownInlineFormatting.Toggle("a big dog", "big ", InlineFormat.Bold));

    [Fact]
    public void Clear_takes_off_every_format_around_the_selection()
    {
        Assert.Equal("a big dog", MarkdownInlineFormatting.Clear("a ~~**big**~~ dog", "big"));
        Assert.Equal("a big dog", MarkdownInlineFormatting.Clear("a ***big*** dog", "big"));
        Assert.Equal("a big dog", MarkdownInlineFormatting.Clear("a *big* dog", "big"));
    }

    [Fact]
    public void Clear_leaves_a_text_without_formats_as_it_is() =>
        Assert.Equal("a big dog", MarkdownInlineFormatting.Clear("a big dog", "big"));
}
