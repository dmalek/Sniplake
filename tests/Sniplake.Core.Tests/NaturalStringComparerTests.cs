using Sniplake.Core.Search;

namespace Sniplake.Core.Tests;

public class NaturalStringComparerTests
{
    [Fact]
    public void Sorts_numbers_by_value()
    {
        var items = new[] { "SMIV Analiza 1", "SMIV Analiza 2", "SMIV Analiza 10", "SMIV Analiza 11",
            "SMIV Analiza 20", "SMIV Analiza 3", "SMIV Analiza 21" };

        var sorted = items.Order(NaturalStringComparer.Instance).ToArray();

        Assert.Equal(["SMIV Analiza 1", "SMIV Analiza 2", "SMIV Analiza 3", "SMIV Analiza 10",
            "SMIV Analiza 11", "SMIV Analiza 20", "SMIV Analiza 21"], sorted);
    }

    [Fact]
    public void Ignores_case_and_handles_leading_zeros()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("a2", "A10") < 0);
        Assert.True(NaturalStringComparer.Instance.Compare("x02", "x10") < 0);
    }

    [Fact]
    public void Handles_null_and_prefixes()
    {
        Assert.True(NaturalStringComparer.Instance.Compare(null, "a") < 0);
        Assert.True(NaturalStringComparer.Instance.Compare("a", "a1") < 0);
        Assert.Equal(0, NaturalStringComparer.Instance.Compare("a1", "A1"));
    }
}
