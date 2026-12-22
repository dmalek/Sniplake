using Sniplake.Core.Models;
using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class TextPlaceholdersTests
{
    [Fact]
    public void Extract_ReturnsDistinctNamesInOrder()
    {
        var names = TextPlaceholders.Extract("SELECT * FROM {{tablica}} WHERE Id = {{ id }} -- {{tablica}}");

        Assert.Equal(new[] { "tablica", "id" }, names);
    }

    [Fact]
    public void Extract_IgnoresExpressionsInBraces()
    {
        Assert.Empty(TextPlaceholders.Extract("{{ 1 + 1 }} {{}} {{a b}}"));
    }

    [Fact]
    public void Apply_ReplacesAllOccurrencesAndKeepsMissing()
    {
        var result = TextPlaceholders.Apply(
            "{{a}}-{{ a }}-{{b}}", new Dictionary<string, string> { ["a"] = "x" });

        Assert.Equal("x-x-{{b}}", result);
    }

    [Fact]
    public void Apply_DoesNotInterpretValueAsPlaceholder()
    {
        var result = TextPlaceholders.Apply("{{a}} {{b}}", new Dictionary<string, string> { ["a"] = "{{b}}", ["b"] = "y" });

        Assert.Equal("{{b}} y", result);
    }

    [Fact]
    public async Task ValueStore_RemembersValuesAcrossInstances()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "values.json");
        try
        {
            await new PlaceholderValueStore(path).SaveAsync(new Dictionary<string, string> { ["tablica"] = "Users" });

            var loaded = await new PlaceholderValueStore(path).GetAsync(new[] { "tablica", "id" });

            Assert.Equal("Users", loaded["tablica"]);
            Assert.False(loaded.ContainsKey("id"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}
