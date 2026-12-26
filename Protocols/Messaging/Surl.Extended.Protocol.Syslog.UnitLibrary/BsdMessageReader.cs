using System.Text;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// Reads what follows the priority in RFC 3164's format, sections 4.1.2 and 4.1.3. It is never
/// malformed: what does not match the header is left in the text.
/// </summary>
internal static class BsdMessageReader
{
    private const int LongestTag = 32;
    private const int TimeLength = 15;
    private const int HostStart = TimeLength + 1;

    // A longer header has no host name Surl reads.
    private const int LongestHeader = HostStart + 255 + 1;

    public static SyslogMessage Read(ReadOnlyMemory<byte> bytes, int priority, ReadOnlyMemory<byte> rest)
    {
        var message = new SyslogMessage
        {
            Format = SyslogMessageFormat.Bsd,
            Bytes = bytes,
            Facility = priority / 8,
            Severity = priority % 8,
            Text = rest,
        };

        if (!TryReadHeader(rest.Span, out var time, out var host, out var headerLength))
        {
            return message;
        }

        var text = rest[headerLength..];
        var tagLength = TagLength(text.Span);
        return message with
        {
            Timestamp = time,
            HostName = host,
            AppName = tagLength == 0 ? null : Encoding.ASCII.GetString(text.Span[..tagLength]),
            Text = text[tagLength..],
        };
    }

    // "Mmm dd hh:mm:ss", a space, a host of 1 to 255 printable US-ASCII characters and a space.
    private static bool TryReadHeader(ReadOnlySpan<byte> rest, out string time, out string host, out int length)
    {
        // Latin-1 gives each byte one character, so the header's length in characters is its length in bytes.
        var text = Encoding.Latin1.GetString(rest[..Math.Min(rest.Length, LongestHeader)]).AsSpan();
        var hostLength = SyslogTimestamps.StartsWithBsd(text) ? text[HostStart..].IndexOf(' ') : -1;
        if (hostLength < 1 || text.Slice(HostStart, hostLength).ContainsAnyExceptInRange('!', '~'))
        {
            (time, host, length) = (string.Empty, string.Empty, 0);
            return false;
        }

        time = text[..TimeLength].ToString();
        host = text.Slice(HostStart, hostLength).ToString();
        length = HostStart + hostLength + 1;
        return true;
    }

    // The letters and digits the text starts with, when there are 1 to 32 of them; else 0.
    private static int TagLength(ReadOnlySpan<byte> text)
    {
        var length = 0;
        while (length < text.Length && length <= LongestTag && char.IsAsciiLetterOrDigit((char)text[length]))
        {
            length++;
        }

        return length > LongestTag ? 0 : length;
    }
}
