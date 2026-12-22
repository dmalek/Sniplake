using System.Text.RegularExpressions;

namespace Sniplake.Core.Items;

/// <summary>
/// Recognises text that obviously holds a secret, so that the assistant does not save it as a plain document. It is a
/// heuristic: it catches the usual shapes (keys, tokens, connection strings, "password: value" lines) and leaves
/// ordinary text alone. The word "password" in a SQL query or in prose is not a finding. It never says what it found.
/// </summary>
public static class SecretCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);

    private const RegexOptions Flags = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // Things that have a shape of their own, whatever the surrounding text says.
    private static readonly (string Kind, Regex Pattern)[] Shapes =
    [
        ("a private key", new(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY", Flags, Timeout)),
        ("an access token", new(@"\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{30,}|\bgithub_pat_[A-Za-z0-9_]{30,}", Flags, Timeout)),
        ("an access key", new(@"\b(?:AKIA|ASIA)[0-9A-Z]{16}\b|\bAIza[0-9A-Za-z_\-]{35}\b", Flags, Timeout)),
        ("an API key", new(@"\bsk-[A-Za-z0-9_\-]{20,}|\bxox[baprs]-[A-Za-z0-9\-]{10,}", Flags, Timeout)),
        ("a JSON web token", new(@"\beyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}", Flags, Timeout)),
        ("an authorization header", new(@"\bBearer\s+[A-Za-z0-9._~+/=\-]{20,}|\bAuthorization\s*:\s*(?:Basic|Bearer)\s+\S{8,}", Flags | RegexOptions.IgnoreCase, Timeout)),
        // scheme://user:password@host
        ("an address with a password", new(@"\b[a-z][a-z0-9+.\-]*://[^/\s:@{]+:(?![^@\s]*\{\{)[^/\s@]{3,}@", Flags | RegexOptions.IgnoreCase, Timeout)),
    ];

    // A connection string: it has server-like settings and a Password=/Pwd= setting with a real value.
    private static readonly Regex ConnectionContext = new(
        @"\b(?:Server|Data Source|Host|User Id|Uid|Initial Catalog|Database)\s*=", Flags | RegexOptions.IgnoreCase, Timeout);

    private static readonly Regex ConnectionPassword = new(
        @"\b(?:Password|Pwd)\s*=\s*(?<value>""[^""]*""|'[^']*'|[^;\r\n]*)", Flags | RegexOptions.IgnoreCase, Timeout);

    // A line that starts with a name such as password, DB_PASSWORD, api_key or token followed by : or =.
    private static readonly Regex NamedValue = new(
        @"^[ \t]*(?:export[ \t]+)?[A-Za-z0-9_.\-]*(?:password|passwd|pwd|secret|api[_\-]?key|token)[ \t]*[:=][ \t]*(?<value>\S[^\r\n]*)\r?$",
        Flags | RegexOptions.IgnoreCase | RegexOptions.Multiline, Timeout);

    /// <summary>Text for the assistant when something was found; null when the text looks harmless.</summary>
    public static string? Check(params string?[] texts)
    {
        var text = string.Join('\n', texts.Where(t => !string.IsNullOrEmpty(t)));
        if (text.Length == 0)
        {
            return null;
        }

        try
        {
            return Find(text) is { } kind ? Refusal(kind) : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return Refusal("text that could not be checked");
        }
    }

    private static string? Find(string text)
    {
        foreach (var (kind, pattern) in Shapes)
        {
            if (pattern.IsMatch(text))
            {
                return kind;
            }
        }

        if (ConnectionContext.IsMatch(text))
        {
            foreach (Match match in ConnectionPassword.Matches(text))
            {
                if (LooksLikeSecret(match.Groups["value"].Value, inConnectionString: true))
                {
                    return "a connection string with a password";
                }
            }
        }

        foreach (Match match in NamedValue.Matches(text))
        {
            if (LooksLikeSecret(match.Groups["value"].Value))
            {
                return "a password, key or token";
            }
        }

        return null;
    }

    /// <summary>A value that could be a real secret: not empty, not a placeholder, parameter or obvious dummy.</summary>
    private static bool LooksLikeSecret(string raw, bool inConnectionString = false)
    {
        var value = raw.Trim().TrimEnd(';', ',').Trim().Trim('"', '\'', '`').Trim();
        if (value.Length < (inConnectionString ? 4 : 6))
        {
            return false;
        }

        // {{lozinka}}, @password, $env:X, ${X}, <password>, %PASSWORD%, ?: something filled in later, not a secret.
        if (value.StartsWith("{{") || value.StartsWith("@") || value.StartsWith("$") || value.StartsWith("<")
            || value.StartsWith("%") || value.StartsWith("?") || value.StartsWith("["))
        {
            return false;
        }

        // Masks and dummies such as ****, xxxx, ......
        if (value.Distinct().Count() <= 2)
        {
            return false;
        }

        // In a connection string any real value is a password. Elsewhere only a single token counts: words, sentences and
        // SQL ("IS NULL", "varchar(50)", "required") are not secrets.
        if (inConnectionString)
        {
            return true;
        }

        if (value.Any(char.IsWhiteSpace) || value.Contains('(') || value.Contains(')'))
        {
            return false;
        }

        var hasDigit = value.Any(char.IsDigit);
        var hasSymbol = value.Any(c => !char.IsLetterOrDigit(c));
        return hasDigit || hasSymbol;
    }

    private static string Refusal(string kind) =>
        $"The text looks like it contains {kind}, so it was not saved. Secrets do not belong in documents: " +
        "tell the user to keep it in a password manager. Remove the secret (for example use a {{placeholder}}) to save the rest.";
}
