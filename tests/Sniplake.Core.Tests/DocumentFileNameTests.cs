using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentFileNameTests
{
    [Theory]
    [InlineData("Pronađi duplikate u tablici", "pronadji-duplikate-u-tablici")]
    [InlineData("Čaša, šećer & žlica!", "casa-secer-zlica")]
    [InlineData("Đurđevac", "djurdjevac")]
    [InlineData("  C# / LINQ:  GroupBy  ", "c-linq-groupby")]
    [InlineData("already-slug_42", "already-slug-42")]
    [InlineData("", "bez-naslova")]
    [InlineData("???", "bez-naslova")]
    [InlineData("CON", "con-1")]
    public void Slugify_ProducesLowercaseAsciiWithHyphens(string title, string expected)
    {
        Assert.Equal(expected, DocumentFileName.Slugify(title));
    }

    [Fact]
    public void Create_AddsExtensionAndNumber()
    {
        Assert.Equal("naslov.md", DocumentFileName.Create("Naslov"));
        Assert.Equal("naslov-2.md", DocumentFileName.Create("Naslov", 2));
        Assert.Equal("naslov-3.md", DocumentFileName.Create("Naslov", 3));
    }
}
