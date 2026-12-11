using System.Collections.Frozen;

namespace Surl.Cli;

/// <summary>
/// Reads one <c>--add-header &lt;pattern&gt;=&lt;Name&gt;: &lt;value&gt;</c> argument (ADR-0209 decisions 2 and 5) into a
/// <see cref="ConfiguredResponseHeader"/>. Every refusal follows <c>option &lt;name&gt;: </c> and names neither the pattern
/// nor the value, so a secret in either never reaches a log.
/// </summary>
internal static class ConfiguredResponseHeaderReader
{
    /// <summary>The most <c>--add-header</c> options one run holds (ADR-0209 decision 3).</summary>
    public const int MaxHeaders = 64;

    /// <summary>An item with no <c>=</c> or no <c>:</c>.</summary>
    public const string NeedsPatternNameAndValue = "needs <pattern>=<Name>: <value>";

    /// <summary>A pattern that is neither <c>*</c> nor starts with <c>/</c>.</summary>
    public const string PatternMustBeStarOrPath = "the path pattern must be * or start with /";

    /// <summary>A field name that is empty or holds a character other than a letter, digit or <c>-</c>.</summary>
    public const string NameMustBeLettersDigitsAndHyphen = "the field name must be letters, digits and - only";

    /// <summary>A value with CR, LF or NUL.</summary>
    public const string ValueMustBeOneLine = "the field value must be one line of text";

    /// <summary>An item past <see cref="ConfigurationItemReader.MaxItemLength"/>.</summary>
    public const string ItemTooLong = "the item is too long";

    /// <summary>An <c>--add-header</c> past <see cref="MaxHeaders"/>.</summary>
    public const string TooManyHeaders = "no more than 64 fields";

    /// <summary><see cref="Read"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredResponseHeader> Reading = new(
        Read,
        new("field", "<pattern>=<Name>: <value>, where the pattern is * or starts with / and * matches any run of characters"));

    private static readonly FrozenSet<string> ReservedNames = FrozenSet.ToFrozenSet(
        [
            "Content-Length", "Transfer-Encoding", "Connection", "Keep-Alive", "Proxy-Connection", "Upgrade", "TE", "Trailer",
            "Host", "Content-Type", "Content-Encoding", "Content-Range", "Set-Cookie", "WWW-Authenticate", "Proxy-Authenticate",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The refusal for a reserved field name.</summary>
    /// <param name="name">The field name as written.</param>
    /// <returns><c>the field &lt;Name&gt; is set by the server</c>, with <c>, use --set-cookie</c> for <c>Set-Cookie</c>.</returns>
    public static string SetByTheServer(string name) =>
        $"the field {name} is set by the server"
        + (name.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase) ? ", use --set-cookie" : string.Empty);

    /// <summary>Reads one <c>--add-header</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The field, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? Read(string argument, out ConfiguredResponseHeader value)
    {
        ArgumentNullException.ThrowIfNull(argument);
        value = new(string.Empty, string.Empty, string.Empty);
        if (argument.Length > ConfigurationItemReader.MaxItemLength)
        {
            return ItemTooLong;
        }

        var equals = argument.IndexOf('=', StringComparison.Ordinal);
        var colon = equals < 0 ? -1 : argument.IndexOf(':', equals + 1);
        if (colon < 0)
        {
            return NeedsPatternNameAndValue;
        }

        var pattern = argument[..equals];
        var name = argument[(equals + 1)..colon];
        var fieldValue = argument[(colon + 1)..].Trim(' ', '\t');
        var failure = Refusal(pattern, name, fieldValue);
        if (failure is null)
        {
            value = new(pattern, name, fieldValue);
        }

        return failure;
    }

    private static string? Refusal(string pattern, string name, string fieldValue)
    {
        if (pattern != "*" && !pattern.StartsWith('/'))
        {
            return PatternMustBeStarOrPath;
        }

        if (name.Length == 0 || !name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            return NameMustBeLettersDigitsAndHyphen;
        }

        if (ReservedNames.Contains(name))
        {
            return SetByTheServer(name);
        }

        return fieldValue.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0 ? ValueMustBeOneLine : null;
    }
}
