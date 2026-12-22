using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Sniplake.Core.Localization;

/// <summary>
/// UI text lookup. Strings live in embedded <c>Strings.&lt;code&gt;.json</c> files (flat key/value objects).
/// English is the default and the fallback for keys missing in another language; a missing key returns the key.
/// </summary>
public static class Loc
{
    public const string DefaultLanguage = "en";

    private static readonly IReadOnlyList<LanguageInfo> SupportedLanguages =
    [
        new("en", "English"),
        new("hr", "Hrvatski"),
    ];

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Cache = new();
    private static IReadOnlyDictionary<string, string> _fallback = Load(DefaultLanguage);
    private static IReadOnlyDictionary<string, string> _current = _fallback;

    public static IReadOnlyList<LanguageInfo> Languages => SupportedLanguages;

    public static string Language { get; private set; } = DefaultLanguage;

    /// <summary>Selects the UI language; unknown or empty codes fall back to English. Call before any UI is created.</summary>
    public static void Initialize(string? languageCode)
    {
        var code = Normalize(languageCode);
        Language = code;
        _current = Load(code);
        var culture = CultureInfo.GetCultureInfo(code);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>Returns the language code (from <see cref="Languages"/>) for a stored value, English if unknown.</summary>
    public static string Normalize(string? languageCode)
    {
        var code = languageCode?.Trim().ToLowerInvariant();
        return SupportedLanguages.Any(l => l.Code == code) ? code! : DefaultLanguage;
    }

    public static string T(string key)
    {
        if (_current.TryGetValue(key, out var text) || _fallback.TryGetValue(key, out text))
        {
            return text;
        }
        return key;
    }

    /// <summary>Looks up <paramref name="key"/> and formats it with <see cref="string.Format(string, object[])"/>.</summary>
    public static string F(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);

    /// <summary>All keys of a language, for consistency tests.</summary>
    public static IReadOnlyDictionary<string, string> GetStrings(string languageCode) => Load(languageCode);

    private static IReadOnlyDictionary<string, string> Load(string code)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(code, out var cached))
            {
                return cached;
            }

            var assembly = typeof(Loc).Assembly;
            var name = $"Sniplake.Core.Localization.Strings.{code}.json";
            using var stream = assembly.GetManifestResourceStream(name)
                               ?? throw new InvalidOperationException($"Missing language resource '{name}'.");
            var strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
                          ?? new Dictionary<string, string>();
            Cache[code] = strings;
            return strings;
        }
    }
}

public sealed record LanguageInfo(string Code, string NativeName)
{
    public override string ToString() => NativeName;
}
