using System.Text;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// The header escapes of STOMP 1.2's "Value Encoding": <c>\r</c>, <c>\n</c>, <c>\c</c> (a colon) and <c>\\</c>. The
/// <c>CONNECT</c> and <c>CONNECTED</c> frames are never escaped; the callers decide that.
/// </summary>
internal static class StompHeaderEscaping
{
    // The characters the escapes stand for; EscapeLetters gives each one's letter, in this order.
    private const string EscapedCharacters = "\r\n:\\";
    private const string EscapeLetters = "rnc\\";

    /// <summary>
    /// Decodes <paramref name="text"/>'s escapes.
    /// </summary>
    /// <param name="text">A header name or value as sent.</param>
    /// <returns>The decoded text, or <see langword="null"/> at an escape the specification does not define, which is fatal.</returns>
    public static string? Decode(string text)
    {
        if (!text.Contains('\\', StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] != '\\')
            {
                builder.Append(text[index]);
                continue;
            }

            index++;
            var letter = index < text.Length ? EscapeLetters.IndexOf(text[index], StringComparison.Ordinal) : -1;
            if (letter < 0)
            {
                return null;
            }

            builder.Append(EscapedCharacters[letter]);
        }

        return builder.ToString();
    }

    /// <summary>Escapes what the specification escapes in <paramref name="text"/>.</summary>
    /// <param name="text">A header name or value the server writes.</param>
    public static string Encode(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            var index = EscapedCharacters.IndexOf(character, StringComparison.Ordinal);
            if (index < 0)
            {
                builder.Append(character);
            }
            else
            {
                builder.Append('\\').Append(EscapeLetters[index]);
            }
        }

        return builder.ToString();
    }
}
