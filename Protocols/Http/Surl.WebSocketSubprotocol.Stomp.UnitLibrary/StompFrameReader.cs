using System.Globalization;
using System.Text;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// Reads one frame from one WebSocket message (STOMP 1.2, "STOMP Frames" and its Augmented BNF): a command line, header lines,
/// an empty line, the body and a NUL, every line ended with LF or CR LF. With <c>content-length</c> exactly that many octets are
/// the body, NUL octets included; without it the body ends at the first NUL. Only line ends may follow the NUL. Headers are
/// decoded by "Value Encoding"'s escapes except on <c>CONNECT</c> and <c>STOMP</c>, and the first of a repeated name is kept.
/// </summary>
internal static class StompFrameReader
{
    /// <summary>The most headers one frame may carry, repeats included.</summary>
    public const int MaxHeaders = 128;

    /// <summary>
    /// Reads <paramref name="message"/>.
    /// </summary>
    /// <param name="message">The message's octets, valid UTF-8.</param>
    public static StompFrameReading Read(byte[] message)
    {
        var position = SkipLineEnds(message, 0);
        if (position == message.Length)
        {
            return StompFrameReading.HeartBeat;
        }

        if (NextLine(message, ref position) is not { Length: > 0 } command)
        {
            return Malformed(StompErrors.MalformedFrame);
        }

        var escaped = command is not ("CONNECT" or "STOMP");
        var headers = new List<KeyValuePair<string, string>>();
        var ended = false;
        while (!ended && NextLine(message, ref position) is { } line)
        {
            ended = line.Length == 0;
            if (!ended && !TryAddHeader(headers, line, escaped, out var problem))
            {
                return Malformed(problem);
            }
        }

        return ended ? ReadBody(message, position, command, headers) : Malformed(StompErrors.MalformedFrame);
    }

    private static StompFrameReading ReadBody(byte[] message, int bodyStart, string command, List<KeyValuePair<string, string>> headers)
    {
        var length = headers.Find(header => header.Key == "content-length").Value;
        int bodyEnd;
        if (length is null)
        {
            bodyEnd = Array.IndexOf(message, (byte)0, bodyStart);
        }
        else if (int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            bodyEnd = count < message.Length - bodyStart && message[bodyStart + count] == 0 ? bodyStart + count : -1;
        }
        else
        {
            return Malformed(StompErrors.MalformedFrame);
        }

        if (bodyEnd < 0 || SkipLineEnds(message, bodyEnd + 1) != message.Length)
        {
            return Malformed(StompErrors.MalformedFrame);
        }

        return new StompFrameReading(new StompFrame(command, headers, message.AsMemory(bodyStart, bodyEnd - bodyStart)), null);
    }

    private static bool TryAddHeader(List<KeyValuePair<string, string>> headers, string line, bool escaped, out string problem)
    {
        problem = StompErrors.MalformedFrame;
        var colon = line.IndexOf(':', StringComparison.Ordinal);
        if (headers.Count >= MaxHeaders)
        {
            problem = StompErrors.TooManyHeaders;

            return false;
        }

        if (colon < 1)
        {
            return false;
        }

        var name = escaped ? StompHeaderEscaping.Decode(line[..colon]) : line[..colon];
        var value = escaped ? StompHeaderEscaping.Decode(line[(colon + 1)..]) : line[(colon + 1)..];
        if (name is null || value is null)
        {
            return false;
        }

        if (!headers.Exists(existing => existing.Key == name))
        {
            headers.Add(new KeyValuePair<string, string>(name, value));
        }

        return true;
    }

    private static StompFrameReading Malformed(string problem) => new(null, problem);

    private static int SkipLineEnds(byte[] message, int position)
    {
        while (position < message.Length && message[position] is (byte)'\n' or (byte)'\r')
        {
            position++;
        }

        return position;
    }

    // The next line without its LF or CR LF, or null when no LF ends it.
    private static string? NextLine(byte[] message, ref int position)
    {
        var lineFeed = Array.IndexOf(message, (byte)'\n', position);
        if (lineFeed < 0)
        {
            return null;
        }

        var contentEnd = lineFeed > position && message[lineFeed - 1] == '\r' ? lineFeed - 1 : lineFeed;
        var line = Encoding.UTF8.GetString(message, position, contentEnd - position);
        position = lineFeed + 1;

        return line;
    }
}
