using System.Globalization;
using System.Text;

namespace Sniplake.Core.Storage;

/// <summary>Builds document file names from titles: lowercase, hyphens, no special characters.</summary>
public static class DocumentFileName
{
    public const string Extension = ".md";
    private const string FallbackName = "bez-naslova";

    // Names Windows does not allow for files, with or without an extension.
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    /// <summary>Returns the name part (no extension), e.g. "Pronađi duplikate!" becomes "pronadi-duplikate".</summary>
    public static string Slugify(string title)
    {
        var sb = new StringBuilder();
        var pendingHyphen = false;

        foreach (var ch in Decompose(title))
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                if (pendingHyphen && sb.Length > 0)
                {
                    sb.Append('-');
                }
                pendingHyphen = false;
                sb.Append(char.ToLowerInvariant(ch));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                pendingHyphen = true; // space, punctuation or any other character separates words
            }
        }

        var slug = sb.ToString();
        if (slug.Length == 0)
        {
            return FallbackName;
        }
        return ReservedNames.Contains(slug) ? slug + "-1" : slug;
    }

    /// <summary>Slug with extension; <paramref name="number"/> above 1 is appended as "-2", "-3"...</summary>
    public static string Create(string title, int number = 1)
    {
        var slug = Slugify(title);
        return (number <= 1 ? slug : $"{slug}-{number}") + Extension;
    }

    private static string Decompose(string title)
    {
        // Strip accents (č -> c); đ has no decomposition so it is mapped by hand.
        return title.Replace("đ", "dj").Replace("Đ", "Dj").Normalize(NormalizationForm.FormD);
    }
}
