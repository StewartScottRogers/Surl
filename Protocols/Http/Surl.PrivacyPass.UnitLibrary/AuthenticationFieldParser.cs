using System.Text;

namespace Surl.PrivacyPass;

/// <summary>
/// Splits a <c>WWW-Authenticate</c> or <c>Authorization</c> field value (RFC 9110 section 11) into its challenges or
/// credentials, each a scheme and its <c>name=value</c> parameters. A token68 after a scheme is skipped. Anything that does not
/// fit the grammar makes the whole field unreadable, so a caller never acts on half of a field.
/// </summary>
internal sealed class AuthenticationFieldParser
{
    /// <summary>The longest field value read.</summary>
    public const int MaximumFieldLength = 16384;

    /// <summary>The most challenges read from one field.</summary>
    public const int MaximumChallenges = 16;

    /// <summary>The most parameters read for one challenge.</summary>
    public const int MaximumParameters = 16;

    private readonly string _text;

    private int _position;

    private AuthenticationFieldParser(string text)
    {
        _text = text;
    }

    /// <summary>Reads a field value.</summary>
    /// <param name="fieldValue">The value.</param>
    /// <returns>The challenges in order, or null when the field is too long or malformed.</returns>
    public static List<AuthenticationChallenge>? Parse(string fieldValue)
    {
        return fieldValue.Length > MaximumFieldLength ? null : new AuthenticationFieldParser(fieldValue).ReadChallenges();
    }

    private static bool IsTokenCharacter(char character)
    {
        return char.IsAsciiLetterOrDigit(character) || "!#$%&'*+-.^_`|~".Contains(character);
    }

    private List<AuthenticationChallenge>? ReadChallenges()
    {
        var challenges = new List<AuthenticationChallenge>();
        var expectsToken68 = false;
        while (true)
        {
            var commaSeen = SkipSeparators();
            if (_position == _text.Length)
            {
                return challenges;
            }

            var word = ReadRun(IsTokenCharacter);
            var step = word.Length == 0 ? ReadStatus.Malformed : ReadNext(challenges, word, ref expectsToken68, commaSeen);
            if (step != ReadStatus.Continue)
            {
                return null;
            }
        }
    }

    private ReadStatus ReadNext(List<AuthenticationChallenge> challenges, string word, ref bool expectsToken68, bool commaSeen)
    {
        if (_position < _text.Length && _text[_position] == '=')
        {
            var equalsCount = ReadRun(static c => c == '=').Length;
            var isParameter = equalsCount == 1 && _position < _text.Length && _text[_position] != ',' && !char.IsWhiteSpace(_text[_position]);
            expectsToken68 = false;
            return isParameter ? ReadParameter(challenges, word) : ReadStatus.Continue;
        }

        if (expectsToken68 && !commaSeen)
        {
            expectsToken68 = false;
            return ReadStatus.Continue;
        }

        if (challenges.Count == MaximumChallenges)
        {
            return ReadStatus.Malformed;
        }

        challenges.Add(new AuthenticationChallenge(word));
        expectsToken68 = true;
        return ReadStatus.Continue;
    }

    private ReadStatus ReadParameter(List<AuthenticationChallenge> challenges, string name)
    {
        var value = ReadValue();
        if (value is null || challenges.Count == 0 || challenges[^1].Parameters.Count == MaximumParameters)
        {
            return ReadStatus.Malformed;
        }

        challenges[^1].Parameters.Add((name, value));
        return ReadStatus.Continue;
    }

    private string? ReadValue()
    {
        return _text[_position] == '"' ? ReadQuotedString() : ReadRun(static c => char.IsAsciiLetterOrDigit(c) || "!#$%&'*+-.^_`|~=/".Contains(c));
    }

    private string? ReadQuotedString()
    {
        var value = new StringBuilder();
        _position++;
        while (_position < _text.Length)
        {
            var character = _text[_position++];
            if (character == '"')
            {
                return value.ToString();
            }

            if (character == '\\' && _position < _text.Length)
            {
                character = _text[_position++];
            }

            value.Append(character);
        }

        return null;
    }

    private string ReadRun(Func<char, bool> isMember)
    {
        var start = _position;
        while (_position < _text.Length && isMember(_text[_position]))
        {
            _position++;
        }

        return _text[start.._position];
    }

    private bool SkipSeparators()
    {
        var commaSeen = false;
        while (_position < _text.Length && (_text[_position] == ',' || char.IsWhiteSpace(_text[_position])))
        {
            commaSeen |= _text[_position] == ',';
            _position++;
        }

        return commaSeen;
    }

    private enum ReadStatus
    {
        Continue,
        Malformed,
    }
}
