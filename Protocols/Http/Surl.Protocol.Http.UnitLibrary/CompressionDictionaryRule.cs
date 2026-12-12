using System.Text;

namespace Surl.Protocol.Http;

/// <summary>
/// One file of the content store that is served as a compression dictionary (RFC 9842; ADR-0214 decisions 2 and 3): its path,
/// the <c>match</c> pattern of the requests it may compress, the request destinations it is limited to and its <c>id</c>.
/// </summary>
public sealed class CompressionDictionaryRule
{
    /// <summary>The most characters a dictionary path or an <c>id</c> may have (ADR-0214 decision 10).</summary>
    public const int MaxTextLength = 1024;

    /// <summary>The most request destinations a rule may name (ADR-0214 decision 10).</summary>
    public const int MaxDestinations = 16;

    private CompressionDictionaryRule(string path, CompressionDictionaryMatchPattern pattern, IReadOnlyList<string> matchDestinations, string id)
    {
        Path = path;
        Pattern = pattern;
        MatchDestinations = matchDestinations;
        Id = id;
    }

    /// <summary>The dictionary file's path in the served content, starting with <c>/</c>.</summary>
    public string Path { get; }

    /// <summary>The requests the dictionary may compress.</summary>
    public CompressionDictionaryMatchPattern Pattern { get; }

    /// <summary>The Fetch request destinations the dictionary is limited to; empty for every destination.</summary>
    public IReadOnlyList<string> MatchDestinations { get; }

    /// <summary>The server's identifier for the dictionary, echoed by the client in <c>Dictionary-ID</c>; empty for none.</summary>
    public string Id { get; }

    /// <summary>
    /// The value of the <c>Use-As-Dictionary</c> field this rule's file is answered with: an RFC 8941 Dictionary holding
    /// <c>match</c>, then <c>match-dest</c> when destinations are named, then <c>id</c> when there is one.
    /// </summary>
    public string UseAsDictionaryValue
    {
        get
        {
            var value = new StringBuilder("match=").Append(Quoted(Pattern.Text));
            if (MatchDestinations.Count > 0)
            {
                value.Append(", match-dest=(").AppendJoin(' ', MatchDestinations.Select(Quoted)).Append(')');
            }

            return (Id.Length == 0 ? value : value.Append(", id=").Append(Quoted(Id))).ToString();
        }
    }

    /// <summary>
    /// Makes a rule, or says why the arguments are refused.
    /// </summary>
    /// <param name="path">The dictionary's path: starts with <c>/</c>, no <c>*</c>, <c>?</c>, <c>#</c>, space or control character.</param>
    /// <param name="match">The <c>match</c> pattern (see <see cref="CompressionDictionaryMatchPattern"/>); <see langword="null"/> for <see cref="CompressionDictionaryMatchPattern.Default"/>.</param>
    /// <param name="matchDestinations">The request destinations, at most <see cref="MaxDestinations"/>; <see langword="null"/> or empty for every destination.</param>
    /// <param name="id">The identifier, printable ASCII of at most <see cref="MaxTextLength"/> characters; <see langword="null"/> or empty for none.</param>
    /// <param name="rule">The rule when the arguments are accepted; otherwise <see langword="null"/>.</param>
    /// <param name="reason">Why they are refused; empty when accepted.</param>
    /// <returns><see langword="true"/> when the rule was made.</returns>
    public static bool TryCreate(string path, string? match, IReadOnlyList<string>? matchDestinations, string? id, out CompressionDictionaryRule? rule, out string reason)
    {
        ArgumentNullException.ThrowIfNull(path);
        rule = null;
        var destinations = matchDestinations ?? [];
        reason = PathRefusal(path);
        if (reason.Length > 0)
        {
            return false;
        }

        if (!CompressionDictionaryMatchPattern.TryParse(match ?? CompressionDictionaryMatchPattern.Default, path, out var pattern, out reason))
        {
            return false;
        }

        var identifier = id ?? string.Empty;
        reason = DestinationsRefusal(destinations);
        reason = reason.Length > 0 ? reason : IdRefusal(identifier);
        if (reason.Length > 0)
        {
            return false;
        }

        rule = new CompressionDictionaryRule(path, pattern!, destinations, identifier);

        return true;
    }

    /// <summary>
    /// Whether a request fits this rule: its path fits <see cref="Pattern"/>, and when it names a destination, the rule names none
    /// or that one (RFC 9842 section 2.2.2; a request with no <c>Sec-Fetch-Dest</c> is matched on its path alone).
    /// </summary>
    /// <param name="requestPath">The request path, with no query or fragment.</param>
    /// <param name="requestDestination">The <c>Sec-Fetch-Dest</c> value, or <see langword="null"/> when the request has none.</param>
    /// <returns><see langword="true"/> when the request fits.</returns>
    public bool Fits(string requestPath, string? requestDestination) =>
        Pattern.Matches(requestPath)
        && (requestDestination is null || MatchDestinations.Count == 0 || MatchDestinations.Contains(requestDestination, StringComparer.OrdinalIgnoreCase));

    private static string PathRefusal(string path)
    {
        if (path.Length == 0 || path[0] != '/' || path.Length > MaxTextLength)
        {
            return $"path: must start with '/' and hold at most {MaxTextLength} characters";
        }

        return path.Any(character => character <= ' ' || character == '\u007f' || "*?#".Contains(character, StringComparison.Ordinal))
            ? "path: must hold no '*', '?', '#', space or control character"
            : string.Empty;
    }

    private static string DestinationsRefusal(IReadOnlyList<string> destinations)
    {
        if (destinations.Count > MaxDestinations)
        {
            return $"match-dest: at most {MaxDestinations} destinations";
        }

        return destinations.Any(destination => destination.Length == 0 || !destination.All(IsDestinationCharacter))
            ? "match-dest: each destination is a token of letters, digits, '-' and '_'"
            : string.Empty;
    }

    private static bool IsDestinationCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_';

    private static string IdRefusal(string id)
    {
        if (id.Length > MaxTextLength)
        {
            return $"id: at most {MaxTextLength} characters";
        }

        return id.Any(character => character is < ' ' or > '~')
            ? "id: printable ASCII only"
            : string.Empty;
    }

    private static string Quoted(string text) =>
        "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
