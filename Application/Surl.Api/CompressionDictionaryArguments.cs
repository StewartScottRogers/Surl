using System.Text;

namespace Surl.Api;

/// <summary>
/// Spells <see cref="SurlServerOptions.CompressionDictionaries"/> as repeated <c>--compression-dictionary</c> options (ADR-0214
/// decision 9, BL-2672), percent-encoding a <c>;</c>, <c>=</c> or <c>%</c> in a value as the option's grammar reads it.
/// </summary>
internal static class CompressionDictionaryArguments
{
    /// <summary>Appends one <c>--compression-dictionary</c> option per dictionary, in order.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        foreach (var dictionary in options.CompressionDictionaries)
        {
            arguments.AddRange(["--compression-dictionary", ToItem(dictionary)]);
        }
    }

    /// <summary>Refuses a null dictionary, an empty path and a destination that is null, empty or holds a comma; <c>surl</c> judges every other value.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">A dictionary is null or has an empty path or a destination that cannot be written.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        if (options.CompressionDictionaries.Any(IsMisused))
        {
            throw new ArgumentException(
                "CompressionDictionaries may not hold null, an empty path, or a match destination that is empty or holds a comma.", nameof(options));
        }
    }

    private static bool IsMisused(SurlCompressionDictionary? dictionary) =>
        dictionary is null
        || string.IsNullOrEmpty(dictionary.Path)
        || (dictionary.MatchDestinations ?? []).Any(destination => string.IsNullOrEmpty(destination) || destination.Contains(',', StringComparison.Ordinal));

    private static string ToItem(SurlCompressionDictionary dictionary)
    {
        var item = new StringBuilder(Encode(dictionary.Path));
        var destinations = dictionary.MatchDestinations ?? [];
        AppendKey(item, "match", dictionary.Match is null ? null : Encode(dictionary.Match));
        AppendKey(item, "match-dest", destinations.Count == 0 ? null : string.Join(',', destinations.Select(Encode)));
        AppendKey(item, "id", dictionary.Id is null ? null : Encode(dictionary.Id));

        return item.ToString();
    }

    private static void AppendKey(StringBuilder item, string key, string? encodedValue)
    {
        if (encodedValue is not null)
        {
            item.Append(';').Append(key).Append('=').Append(encodedValue);
        }
    }

    private static string Encode(string text) =>
        text.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace("=", "%3D", StringComparison.Ordinal);
}
