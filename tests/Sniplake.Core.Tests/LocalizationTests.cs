using System.Text.RegularExpressions;
using Sniplake.Core.Localization;

namespace Sniplake.Core.Tests;

[Collection(LocalizationCollection.Name)]
public class LocalizationTests
{
    [Fact]
    public void AllLanguagesHaveTheSameKeys()
    {
        var english = Loc.GetStrings("en").Keys.ToHashSet();
        foreach (var language in Loc.Languages)
        {
            var keys = Loc.GetStrings(language.Code).Keys.ToHashSet();
            Assert.Empty(english.Except(keys));
            Assert.Empty(keys.Except(english));
        }
    }

    [Fact]
    public void AllLanguagesUseTheSameFormatPlaceholders()
    {
        var english = Loc.GetStrings("en");
        foreach (var language in Loc.Languages)
        {
            foreach (var (key, text) in Loc.GetStrings(language.Code))
            {
                Assert.True(Placeholders(english[key]).SetEquals(Placeholders(text)), $"{language.Code}: {key}");
            }
        }
    }

    [Fact]
    public void UnknownLanguageFallsBackToEnglish()
    {
        Assert.Equal("en", Loc.Normalize("xx"));
        Assert.Equal("en", Loc.Normalize(null));
        Assert.Equal("hr", Loc.Normalize(" HR "));
    }

    [Fact]
    public void MissingKeyReturnsTheKey()
    {
        Loc.Initialize("hr");
        try
        {
            Assert.Equal("no.such.key", Loc.T("no.such.key"));
            Assert.Equal("Odustani", Loc.T("common.cancel"));
        }
        finally
        {
            Loc.Initialize("en");
        }
        Assert.Equal("Cancel", Loc.T("common.cancel"));
    }

    private static HashSet<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)[^}]*\}").Select(m => m.Groups[1].Value).ToHashSet();
}
