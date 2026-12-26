namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// Reads one syslog message, without framing, as ADR-0232 decision 6 says: a priority
/// (RFC 5424 section 6.2.1), then RFC 5424 when <c>1 </c> follows, else RFC 3164.
/// </summary>
public static class SyslogMessageReader
{
    private const int HighestPriority = 191;
    private const int MostPriorityDigits = 3;

    /// <summary>Reads <paramref name="bytes"/>. It never throws: what cannot be read is malformed.</summary>
    /// <param name="bytes">The message as received. The result refers to these bytes.</param>
    /// <returns>The message.</returns>
    public static SyslogMessage Read(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return SyslogMessage.Malformed(bytes, "empty message");
        }

        if (ReadPriority(bytes.Span, out var priority, out var length) is { } reason)
        {
            return SyslogMessage.Malformed(bytes, reason);
        }

        var rest = bytes[length..];
        return rest.Span.StartsWith("1 "u8)
            ? Rfc5424MessageReader.Read(bytes, priority, rest[2..])
            : BsdMessageReader.Read(bytes, priority, rest);
    }

    // Reads "<PRIVAL>"; null when it is valid, else why it is not. Length is the bytes it takes.
    private static string? ReadPriority(ReadOnlySpan<byte> bytes, out int priority, out int length)
    {
        priority = 0;
        length = 0;
        var close = bytes[..Math.Min(bytes.Length, MostPriorityDigits + 2)].IndexOf((byte)'>');
        if (bytes[0] != '<' || close < 2 || bytes[1..close].ContainsAnyExceptInRange((byte)'0', (byte)'9'))
        {
            return "no priority";
        }

        var digits = bytes[1..close];
        if (digits.Length > 1 && digits[0] == '0')
        {
            return "priority with a leading zero";
        }

        foreach (var digit in digits)
        {
            priority = (priority * 10) + (digit - '0');
        }

        length = close + 1;
        return priority > HighestPriority ? "priority over 191" : null;
    }
}
