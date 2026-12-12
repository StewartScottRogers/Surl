using System.Text;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// Keeps a credential out of the exchange log and the event stream (ADR-0182): the <c>passcode</c> header of a <c>CONNECT</c> or
/// <c>STOMP</c> frame is written as <c>****</c>; every other byte, <c>login</c> included, is as received. It works on the text,
/// so a malformed frame is redacted as far as it goes.
/// </summary>
internal static class StompRedactor
{
    private const string PasscodePrefix = "passcode:";

    /// <summary>
    /// Redacts <paramref name="text"/>.
    /// </summary>
    /// <param name="text">A message's text.</param>
    /// <returns>The text with the passcode of an opening frame hidden; any other text as it is.</returns>
    public static string Redact(string text)
    {
        var builder = new StringBuilder(text.Length);
        var position = 0;
        var commandSeen = false;
        while (position < text.Length)
        {
            var lineFeed = text.IndexOf('\n', position);
            var end = lineFeed < 0 ? text.Length : lineFeed + 1;
            var line = text[position..end];
            var content = line.TrimEnd('\r', '\n');
            if (content.Length > 0 && !commandSeen)
            {
                if (content is not ("CONNECT" or "STOMP"))
                {
                    return text;
                }

                commandSeen = true;
            }
            else if (commandSeen && content.Length == 0)
            {
                return builder.Append(text, position, text.Length - position).ToString();
            }
            else if (content.StartsWith(PasscodePrefix, StringComparison.Ordinal))
            {
                line = string.Concat(PasscodePrefix, "****", line.AsSpan(content.Length));
            }

            builder.Append(line);
            position = end;
        }

        return builder.ToString();
    }
}
