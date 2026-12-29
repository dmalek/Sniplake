using Sniplake.Core.Localization;

namespace Sniplake.Core.Actions;

/// <summary>An action that comes with Sniplake: <see cref="Key"/> is the same in every language, the title and the prompt are not.</summary>
public sealed record DefaultAction(string Key, string Title, string Instructions);

/// <summary>
/// The actions built into Sniplake (resources of this assembly, one folder per UI language; the first line of a file is
/// <c># Title</c>, the rest is the prompt). They are never written on their own: the person adds them to <c>actions/</c> from the
/// Actions page and may delete or change them afterwards.
/// </summary>
public static class DefaultActions
{
    private const string ResourcePrefix = "Sniplake.Core.Actions.DefaultActions.";

    /// <summary>The built-in actions in the given language (the UI language by default); one with no text in it comes in English.</summary>
    public static IReadOnlyList<DefaultAction> All(string? language = null)
    {
        var wanted = Loc.Normalize(language ?? Loc.Language);
        var assembly = typeof(DefaultActions).Assembly;
        var english = KeysOf(assembly, Loc.DefaultLanguage);
        var actions = new List<DefaultAction>();
        foreach (var key in english)
        {
            var text = Read(assembly, wanted, key) ?? Read(assembly, Loc.DefaultLanguage, key);
            if (text is not null)
            {
                actions.Add(Parse(key, text));
            }
        }

        return actions.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static List<string> KeysOf(System.Reflection.Assembly assembly, string language)
    {
        var prefix = ResourcePrefix + language + ".";
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
            .Select(n => n[prefix.Length..^3])
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static string? Read(System.Reflection.Assembly assembly, string language, string key)
    {
        using var stream = assembly.GetManifestResourceStream($"{ResourcePrefix}{language}.{key}.md");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    private static DefaultAction Parse(string key, string text)
    {
        var lines = text.Split('\n');
        var title = lines[0].TrimStart('#').Trim();
        var body = string.Join('\n', lines.Skip(1)).Trim();
        return new DefaultAction(key, title.Length > 0 ? title : key, body);
    }
}
