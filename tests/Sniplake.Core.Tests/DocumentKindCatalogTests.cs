using System.Text.RegularExpressions;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

/// <summary>Every <see cref="DocumentKind"/> is fully described in one place; a new value cannot be left half done.</summary>
public class DocumentKindCatalogTests
{
    private static readonly DocumentKind[] AllKinds = Enum.GetValues<DocumentKind>();

    [Fact]
    public void Every_kind_has_exactly_one_definition_and_is_in_the_default_order()
    {
        Assert.Equal(AllKinds.Length, DocumentKinds.Definitions.Count);
        Assert.Equal(AllKinds.Order(), DocumentKinds.Ordered.Order());
        foreach (var kind in AllKinds)
        {
            Assert.Equal(kind, DocumentKinds.Of(kind).Kind);
            Assert.Equal(DocumentKinds.Ordered.ToList().IndexOf(kind), DocumentKinds.DefaultIndex(kind));
        }
    }

    [Fact]
    public void Keys_are_unique_and_plain()
    {
        var keys = DocumentKinds.Definitions.Select(d => d.Key).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // The key is stored in .sniplake-project.json and shown to the assistant, so it stays a lower-case slug.
        Assert.All(keys, key => Assert.Matches("^[a-z][a-z0-9-]*$", key));
        Assert.All(DocumentKinds.Definitions, d => Assert.False(string.IsNullOrWhiteSpace(d.Purpose)));
    }

    [Fact]
    public void A_kind_without_a_definition_fails_instead_of_behaving_like_another()
    {
        var undefined = (DocumentKind)999;

        Assert.Throws<InvalidOperationException>(() => DocumentKinds.Key(undefined));
        Assert.Throws<InvalidOperationException>(() => DocumentKinds.Purpose(undefined));
        Assert.Throws<InvalidOperationException>(() => DocumentKinds.TemplateText(undefined));
    }

    [Fact]
    public void Every_templated_kind_has_a_built_in_template_and_the_others_have_none()
    {
        foreach (var kind in AllKinds)
        {
            if (DocumentKinds.HasTemplate(kind))
            {
                var text = DocumentKinds.TemplateText(kind);
                Assert.StartsWith("---\n_name: ", text);
                Assert.Contains("_title: \"{{title}}\"", text);
                Assert.DoesNotContain('\r', text);
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => DocumentKinds.TemplateText(kind));
            }
        }
        Assert.DoesNotContain(DocumentKind.Note, DocumentKinds.Templated);
    }

    [Fact]
    public void Every_language_has_a_template_for_every_templated_kind_with_the_same_structure()
    {
        foreach (var kind in DocumentKinds.Templated)
        {
            var english = DocumentKinds.TemplateText(kind, "en");
            foreach (var language in Loc.Languages)
            {
                var text = DocumentKinds.TemplateText(kind, language.Code);

                // The front matter (placeholders and fields) is the same; only the name and the headings are translated.
                Assert.Equal(FrontMatter(english), FrontMatter(text));
                Assert.Equal(Headings(english).Count, Headings(text).Count);
                if (language.Code != "en")
                {
                    Assert.NotEqual(english, text);
                }
            }
        }
    }

    [Fact]
    public void A_language_without_a_template_falls_back_to_english()
    {
        foreach (var kind in DocumentKinds.Templated)
        {
            Assert.Equal(DocumentKinds.TemplateText(kind, "en"), DocumentKinds.TemplateText(kind, "xx"));
        }
    }

    // Everything but the translated name line.
    private static List<string> FrontMatter(string text) =>
        text.Split('\n').TakeWhile(line => line != string.Empty).Where(line => !line.StartsWith("_name:")).ToList();

    private static List<string> Headings(string text) => text.Split('\n').Where(line => line.StartsWith("## ")).ToList();

    [Fact]
    public void A_new_project_starts_with_the_usual_kinds()
    {
        Assert.Equal([DocumentKind.Note, DocumentKind.Plan, DocumentKind.Summary], DocumentKinds.ForNewProject);
    }

    [Fact]
    public void Every_kind_has_its_texts_in_every_language()
    {
        foreach (var language in Loc.Languages)
        {
            var strings = Loc.GetStrings(language.Code);
            foreach (var kind in AllKinds)
            {
                Assert.True(strings.ContainsKey(DocumentKinds.LabelKey(kind)), $"{language.Code}: {DocumentKinds.LabelKey(kind)}");
                Assert.True(strings.ContainsKey(DocumentKinds.LabelKey(kind) + ".desc"), $"{language.Code}: {DocumentKinds.LabelKey(kind)}.desc");
            }
        }
    }
}
