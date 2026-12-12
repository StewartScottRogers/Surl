namespace Surl.Cli;

/// <summary>
/// Reads one <c>--compression-dictionary &lt;path&gt;[;match=..][;match-dest=..][;id=..]</c> argument (ADR-0214 decision 2) into a
/// <see cref="ConfiguredCompressionDictionary"/>. It checks the shape of the argument and counts the items; whether a path, a
/// <c>match</c> pattern, a destination or an <c>id</c> is acceptable is the rule's own check, made by <c>Surl.Composition</c>.
/// Every refusal follows <c>option &lt;name&gt;: </c> and names neither the path nor a value.
/// </summary>
internal static class ConfiguredCompressionDictionaryReader
{
    /// <summary>The most <c>--compression-dictionary</c> options one run holds (ADR-0214 decision 10).</summary>
    public const int MaxDictionaries = 16;

    /// <summary>An argument that starts with <c>;</c>, so names no path.</summary>
    public const string NeedsPath = "needs <path>[;match=<pattern>][;match-dest=<dest>[,<dest>...]][;id=<text>]";

    /// <summary>A <c>;</c> part that is not <c>key=value</c> with a key and a value.</summary>
    public const string NeedsKeyAndValue = "each ; part needs key=value with a key and a value";

    /// <summary>A key other than <c>match</c>, <c>match-dest</c> and <c>id</c>.</summary>
    public const string UnknownKey = "the keys are match, match-dest and id";

    /// <summary>A key given twice in one item.</summary>
    public const string KeyGivenTwice = "a key is given twice in one item";

    /// <summary>A path an earlier <c>--compression-dictionary</c> gave.</summary>
    public const string PathGivenTwice = "path: the dictionary path is given twice";

    /// <summary>A <c>--compression-dictionary</c> past <see cref="MaxDictionaries"/>.</summary>
    public const string TooManyDictionaries = "no more than 16 dictionaries";

    private const string MatchKey = "match";
    private const string MatchDestinationKey = "match-dest";
    private const string IdKey = "id";

    /// <summary><see cref="Read"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredCompressionDictionary> Reading = new(
        Read,
        new("dictionary", "<path>[;match=<pattern>][;match-dest=<dest>[,<dest>...]][;id=<text>], where the path starts with / and a ; = or % in a value is written %3B, %3D or %25"));

    /// <summary>Reads one <c>--compression-dictionary</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The dictionary, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? Read(string argument, out ConfiguredCompressionDictionary value)
    {
        ArgumentNullException.ThrowIfNull(argument);
        value = new(string.Empty, null, [], null);
        var parts = argument.Split(';');
        if (parts[0].Length == 0)
        {
            return NeedsPath;
        }

        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in parts.Skip(1))
        {
            var equals = part.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0 || equals == part.Length - 1)
            {
                return NeedsKeyAndValue;
            }

            var key = part[..equals];
            if (key is not (MatchKey or MatchDestinationKey or IdKey))
            {
                return UnknownKey;
            }

            if (!keys.TryAdd(key, Decode(part[(equals + 1)..])))
            {
                return KeyGivenTwice;
            }
        }

        value = new(
            Decode(parts[0]),
            keys.GetValueOrDefault(MatchKey),
            keys.TryGetValue(MatchDestinationKey, out var destinations) ? destinations.Split(',') : [],
            keys.GetValueOrDefault(IdKey));
        return null;
    }

    /// <summary>
    /// Finds why the newest of the dictionaries read so far is refused: it is past <see cref="MaxDictionaries"/>, or an earlier one has its path.
    /// </summary>
    /// <param name="dictionaries">Every dictionary read so far, in command-line order, the newest last.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(IReadOnlyList<ConfiguredCompressionDictionary> dictionaries)
    {
        ArgumentNullException.ThrowIfNull(dictionaries);
        if (dictionaries.Count > MaxDictionaries)
        {
            return TooManyDictionaries;
        }

        var latest = dictionaries[^1].Path;
        return dictionaries.Take(dictionaries.Count - 1).Any(earlier => earlier.Path == latest) ? PathGivenTwice : null;
    }

    private static string Decode(string text) =>
        text.Replace("%3B", ";", StringComparison.OrdinalIgnoreCase)
            .Replace("%3D", "=", StringComparison.OrdinalIgnoreCase)
            .Replace("%25", "%", StringComparison.Ordinal);
}
