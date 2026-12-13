using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads <c>--accept-ch</c>, <c>--critical-ch</c> and <c>--vary</c> (ADR-0226 decisions 3, 4 and 6). Every refusal follows
/// <c>option &lt;name&gt;: </c>, is a fixed text and echoes neither a pattern nor a value.
/// </summary>
internal static class ClientHintOptionReader
{
    /// <summary>The most <c>--accept-ch</c> or <c>--critical-ch</c> items one run holds each.</summary>
    public const int MaxHeaderItems = 64;

    /// <summary>The most <c>--vary</c> items one run holds.</summary>
    public const int MaxVariantRules = 64;

    /// <summary>The most hints one item names.</summary>
    public const int MaxHints = 32;

    /// <summary>The most bytes a <c>--vary</c> value holds.</summary>
    public const int MaxValueBytes = 256;

    /// <summary>A <c>--accept-ch</c> or <c>--critical-ch</c> item with no <c>=</c>.</summary>
    public const string NeedsPatternAndHints = "needs <pattern>=<hint>[,<hint>...]";

    /// <summary>A <c>--vary</c> item without its field, value and file.</summary>
    public const string NeedsPatternFieldValueAndFile = "needs <pattern>=<Field>:<value>=<file>";

    /// <summary>A pattern that is neither <c>*</c> nor starts with <c>/</c>.</summary>
    public const string PatternMustBeStarOrPath = "the path pattern must be * or start with /";

    /// <summary>A hint that is empty or holds a character other than a letter, digit or <c>-</c>.</summary>
    public const string HintMustBeLettersDigitsAndHyphen = "the hint name must be letters, digits and - only";

    /// <summary>A field that is empty or holds a character other than a letter, digit or <c>-</c>.</summary>
    public const string FieldMustBeLettersDigitsAndHyphen = "the field name must be letters, digits and - only";

    /// <summary>An item naming more than <see cref="MaxHints"/> hints.</summary>
    public const string TooManyHints = "no more than 32 hints";

    /// <summary>A <c>--vary</c> value past <see cref="MaxValueBytes"/>.</summary>
    public const string ValueTooLong = "the value is too long";

    /// <summary>A <c>--vary</c> file that is empty or is not a path in the served folder.</summary>
    public const string FileMustBeAServedPath = "the file name must be a path in the served folder";

    /// <summary>An item past <see cref="ConfigurationItemReader.MaxItemLength"/>.</summary>
    public const string ItemTooLong = "the item is too long";

    /// <summary>An <c>--accept-ch</c> or <c>--critical-ch</c> past <see cref="MaxHeaderItems"/>.</summary>
    public const string TooManyItems = "no more than 64 items";

    /// <summary>A <c>--vary</c> past <see cref="MaxVariantRules"/>.</summary>
    public const string TooManyRules = "no more than 64 rules";

    /// <summary><see cref="ReadHeader"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredClientHintHeader> HeaderReading = new(
        ReadHeader,
        new("hints", "<pattern>=<hint>[,<hint>...], where the pattern is * or starts with / and each hint is a header name such as Sec-CH-UA-Mobile"));

    /// <summary><see cref="ReadVariant"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredClientHintVariant> VariantReading = new(
        ReadVariant,
        new("variant", "<pattern>=<Field>:<value>=<file>, where the pattern is * or starts with /, the value may use * and the file is a path in the served folder"));

    /// <summary>The refusal for a field a <c>--vary</c> may not select by.</summary>
    /// <param name="name">The field name as written.</param>
    /// <returns><c>the field &lt;Name&gt; cannot select a file</c>.</returns>
    public static string CannotSelectAFile(string name) => $"the field {name} cannot select a file";

    /// <summary>The refusal for a critical hint no <c>--accept-ch</c> item with the same pattern names.</summary>
    /// <param name="name">The hint name as written.</param>
    /// <returns>The reason, naming the hint and never the pattern.</returns>
    public static string NotAdvertised(string name) => $"the hint {name} is not in an --accept-ch item with the same pattern";

    /// <summary>Reads one <c>--accept-ch</c> or <c>--critical-ch</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The item, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadHeader(string argument, out ConfiguredClientHintHeader value)
    {
        ArgumentNullException.ThrowIfNull(argument);
        value = new(string.Empty, []);
        var equals = argument.IndexOf('=', StringComparison.Ordinal);
        IReadOnlyList<string> hints = [];
        var failure = argument.Length > ConfigurationItemReader.MaxItemLength ? ItemTooLong
            : equals < 0 ? NeedsPatternAndHints
            : HeaderRefusal(argument[..equals], argument[(equals + 1)..], out hints);
        if (failure is null)
        {
            value = new(argument[..equals], hints);
        }

        return failure;
    }

    /// <summary>Reads one <c>--vary</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The rule, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadVariant(string argument, out ConfiguredClientHintVariant value)
    {
        ArgumentNullException.ThrowIfNull(argument);
        value = new(string.Empty, string.Empty, string.Empty, string.Empty);
        if (argument.Length > ConfigurationItemReader.MaxItemLength)
        {
            return ItemTooLong;
        }

        var equals = argument.IndexOf('=', StringComparison.Ordinal);
        var colon = equals < 0 ? -1 : argument.IndexOf(':', equals + 1);
        var lastEquals = argument.LastIndexOf('=');
        if (colon < 0 || lastEquals < colon)
        {
            return NeedsPatternFieldValueAndFile;
        }

        var pattern = argument[..equals];
        var field = argument[(equals + 1)..colon];
        var valuePattern = argument[(colon + 1)..lastEquals].Trim(' ', '\t');
        var file = argument[(lastEquals + 1)..];
        var failure = VariantRefusal(pattern, field, valuePattern, file);
        if (failure is null)
        {
            value = new(pattern, field, valuePattern, file.StartsWith('/') ? file : "/" + file);
        }

        return failure;
    }

    /// <summary>
    /// Refuses a <c>--critical-ch</c> hint no <c>--accept-ch</c> item with the identical pattern text names (ADR-0226 decision 4),
    /// once the whole line is read.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine)
    {
        foreach (var item in commandLine.CriticalClientHints)
        {
            var advertised = commandLine.AcceptClientHints
                .Where(accept => accept.PathPattern == item.PathPattern)
                .SelectMany(accept => accept.Hints)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = item.Hints.FirstOrDefault(hint => !advertised.Contains(hint));
            if (missing is not null)
            {
                return new CommandLineFailure(SurlExitCode.FailedInit, $"option --critical-ch: {NotAdvertised(missing)}", FollowedByTryHelpLine: true);
            }
        }

        return null;
    }

    private static string? HeaderRefusal(string pattern, string hintList, out IReadOnlyList<string> hints)
    {
        hints = [];
        if (!IsPattern(pattern))
        {
            return PatternMustBeStarOrPath;
        }

        var names = hintList.Split(',').Select(name => name.Trim(' ', '\t')).ToArray();
        if (names.Length > MaxHints)
        {
            return TooManyHints;
        }

        if (!names.All(IsToken))
        {
            return HintMustBeLettersDigitsAndHyphen;
        }

        hints = [.. names.Distinct(StringComparer.OrdinalIgnoreCase)];

        return null;
    }

    private static string? VariantRefusal(string pattern, string field, string valuePattern, string file)
    {
        if (!IsPattern(pattern))
        {
            return PatternMustBeStarOrPath;
        }

        if (!IsToken(field))
        {
            return FieldMustBeLettersDigitsAndHyphen;
        }

        if (field.Equals("Authorization", StringComparison.OrdinalIgnoreCase) || field.Equals("Cookie", StringComparison.OrdinalIgnoreCase))
        {
            return CannotSelectAFile(field);
        }

        if (Encoding.UTF8.GetByteCount(valuePattern) > MaxValueBytes)
        {
            return ValueTooLong;
        }

        return IsServedPath(file) ? null : FileMustBeAServedPath;
    }

    private static bool IsPattern(string pattern) => pattern == "*" || pattern.StartsWith('/');

    private static bool IsToken(string name) =>
        name.Length > 0 && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private static bool IsServedPath(string file) =>
        file.Length > 0
        && file.IndexOfAny(['\r', '\n', '\0', '\\']) < 0
        && !file.Split('/').Any(segment => segment is "." or "..");
}
