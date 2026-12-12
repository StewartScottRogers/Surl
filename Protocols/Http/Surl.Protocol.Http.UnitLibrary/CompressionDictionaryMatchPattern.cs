namespace Surl.Protocol.Http;

/// <summary>
/// The <c>match</c> pattern of a compression dictionary (RFC 9842 section 2.1.1; ADR-0214 decision 2): the subset of a URL
/// Pattern pathname that Surl supports, which is literal characters, <c>*</c> (any run of characters, <c>/</c> included) and
/// <c>:name</c> (one non-empty path segment). Every other pattern syntax is refused with a reason, as RFC 9842 allows no
/// regular expressions. Literals are compared case-sensitively with the percent-encoded request path.
/// </summary>
public sealed class CompressionDictionaryMatchPattern
{
    /// <summary>The most characters a pattern may have (ADR-0214 decision 10).</summary>
    public const int MaxLength = 1024;

    /// <summary>The pattern of a dictionary given none: the whole site.</summary>
    public const string Default = "/*";

    private const string UnsupportedSyntax = "(){}+?#\\";

    private readonly IReadOnlyList<Token> tokens;

    private CompressionDictionaryMatchPattern(string text, IReadOnlyList<Token> tokens)
    {
        Text = text;
        this.tokens = tokens;
    }

    /// <summary>The pattern as written, which is what the <c>Use-As-Dictionary</c> field carries.</summary>
    public string Text { get; }

    /// <summary>
    /// Reads a pattern, or says why it is refused.
    /// </summary>
    /// <param name="text">The pattern, absolute (starting with <c>/</c>) or relative to the dictionary's directory.</param>
    /// <param name="dictionaryPath">The dictionary's path, whose directory a relative pattern is resolved against.</param>
    /// <param name="pattern">The pattern when it is supported; otherwise <see langword="null"/>.</param>
    /// <param name="reason">Why it is refused; empty when it is supported.</param>
    /// <returns><see langword="true"/> when the pattern is supported.</returns>
    public static bool TryParse(string text, string dictionaryPath, out CompressionDictionaryMatchPattern? pattern, out string reason)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(dictionaryPath);
        pattern = null;
        reason = RefusalOf(text);
        if (reason.Length > 0)
        {
            return false;
        }

        var resolved = text.StartsWith('/') ? text : dictionaryPath[..(dictionaryPath.LastIndexOf('/') + 1)] + text;
        var tokens = new List<Token>();
        reason = Tokenize(resolved, tokens);
        if (reason.Length > 0)
        {
            return false;
        }

        pattern = new CompressionDictionaryMatchPattern(text, tokens);

        return true;
    }

    /// <summary>Whether <paramref name="requestPath"/> fits the pattern as a whole.</summary>
    /// <param name="requestPath">The request path, with no query or fragment.</param>
    /// <returns><see langword="true"/> when the whole path fits.</returns>
    public bool Matches(string requestPath)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        var reachable = new bool[requestPath.Length + 1];
        reachable[0] = true;
        foreach (var token in tokens)
        {
            reachable = token.Kind switch
            {
                TokenKind.Literal => AfterLiteral(reachable, requestPath, token.Text),
                TokenKind.AnyRun => AfterAnyRun(reachable),
                _ => AfterSegment(reachable, requestPath),
            };
        }

        return reachable[^1];
    }

    private static string RefusalOf(string text)
    {
        if (text.Length == 0)
        {
            return "match: the pattern is empty";
        }

        if (text.Length > MaxLength)
        {
            return $"match: the pattern is longer than {MaxLength} characters";
        }

        var unsupported = text.FirstOrDefault(character => UnsupportedSyntax.Contains(character));
        if (unsupported != '\0')
        {
            return $"match: '{unsupported}' is URL pattern syntax Surl does not support; only literals, * and :name are";
        }

        return text.Any(character => character is <= ' ' or > '~')
            ? "match: the pattern holds a space, control or non-ASCII character; write it percent-encoded"
            : string.Empty;
    }

    private static string Tokenize(string resolved, List<Token> tokens)
    {
        var literal = new System.Text.StringBuilder();
        for (var index = 0; index < resolved.Length; index++)
        {
            var character = resolved[index];
            if (character is not ('*' or ':'))
            {
                literal.Append(character);

                continue;
            }

            FlushLiteral(literal, tokens);
            if (character == '*')
            {
                tokens.Add(new Token(TokenKind.AnyRun, string.Empty));

                continue;
            }

            var nameEnd = NameEnd(resolved, index + 1);
            if (nameEnd == index + 1)
            {
                return "match: ':' must be followed by a name of letters, digits, '_' or '$', not starting with a digit";
            }

            tokens.Add(new Token(TokenKind.Segment, resolved[(index + 1)..nameEnd]));
            index = nameEnd - 1;
        }

        FlushLiteral(literal, tokens);

        return string.Empty;
    }

    private static int NameEnd(string text, int start)
    {
        var end = start;
        while (end < text.Length && IsNameCharacter(text[end], end == start))
        {
            end++;
        }

        return end;
    }

    private static bool IsNameCharacter(char character, bool isFirst) =>
        char.IsAsciiLetter(character) || character is '_' or '$' || (!isFirst && char.IsAsciiDigit(character));

    private static void FlushLiteral(System.Text.StringBuilder literal, List<Token> tokens)
    {
        if (literal.Length == 0)
        {
            return;
        }

        tokens.Add(new Token(TokenKind.Literal, literal.ToString()));
        literal.Clear();
    }

    private static bool[] AfterLiteral(bool[] reachable, string path, string literal)
    {
        var next = new bool[reachable.Length];
        for (var start = 0; start < reachable.Length; start++)
        {
            if (reachable[start] && path.AsSpan(start).StartsWith(literal, StringComparison.Ordinal))
            {
                next[start + literal.Length] = true;
            }
        }

        return next;
    }

    private static bool[] AfterAnyRun(bool[] reachable)
    {
        var next = new bool[reachable.Length];
        var seen = false;
        for (var end = 0; end < reachable.Length; end++)
        {
            seen |= reachable[end];
            next[end] = seen;
        }

        return next;
    }

    private static bool[] AfterSegment(bool[] reachable, string path)
    {
        var next = new bool[reachable.Length];
        var seen = false;
        for (var end = 1; end < reachable.Length; end++)
        {
            seen |= reachable[end - 1];
            if (path[end - 1] == '/')
            {
                seen = false;

                continue;
            }

            next[end] = seen;
        }

        return next;
    }

    private enum TokenKind
    {
        Literal,
        AnyRun,
        Segment,
    }

    private sealed record Token(TokenKind Kind, string Text);
}
