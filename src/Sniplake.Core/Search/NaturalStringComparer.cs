using System.Globalization;

namespace Sniplake.Core.Search;

/// <summary>
/// Culture-aware, case-insensitive comparer that orders runs of digits by numeric value
/// ("Item 2" &lt; "Item 10"), so titles sort the way people expect.
/// </summary>
public sealed class NaturalStringComparer : IComparer<string?>
{
    public static NaturalStringComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var si = i;
                var sj = j;
                while (i < x.Length && char.IsAsciiDigit(x[i])) i++;
                while (j < y.Length && char.IsAsciiDigit(y[j])) j++;

                var a = x.AsSpan(si, i - si).TrimStart('0');
                var b = y.AsSpan(sj, j - sj).TrimStart('0');
                if (a.Length != b.Length) return a.Length < b.Length ? -1 : 1;
                var numeric = a.CompareTo(b, StringComparison.Ordinal);
                if (numeric != 0) return numeric;
            }
            else
            {
                var si = i;
                var sj = j;
                while (i < x.Length && !char.IsAsciiDigit(x[i])) i++;
                while (j < y.Length && !char.IsAsciiDigit(y[j])) j++;

                var text =CultureInfo.CurrentCulture.CompareInfo.Compare(
                    x.AsSpan(si, i - si), y.AsSpan(sj, j - sj), CompareOptions.IgnoreCase);
                if (text != 0) return text;
            }
        }

        var rest = (x.Length - i).CompareTo(y.Length - j);
        return rest != 0 ? rest : string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
    }
}
