using System.Text;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>Reads what follows <c>&lt;priority&gt;1 </c>: RFC 5424 section 6's header, structured data and MSG.</summary>
internal static class Rfc5424MessageReader
{
    private const string Nil = "-";

    public static SyslogMessage Read(ReadOnlyMemory<byte> bytes, int priority, ReadOnlyMemory<byte> rest)
    {
        if (!TryReadHeader(ref rest, out var header, out var reason))
        {
            return SyslogMessage.Malformed(bytes, reason);
        }

        var end = StructuredDataReader.Read(rest.Span, out var structuredDataReason);
        if (structuredDataReason is not null)
        {
            return SyslogMessage.Malformed(bytes, structuredDataReason);
        }

        var structuredData = Encoding.UTF8.GetString(rest.Span[..end]);
        return new SyslogMessage
        {
            Format = SyslogMessageFormat.Rfc5424,
            Bytes = bytes,
            Facility = priority / 8,
            Severity = priority % 8,
            Timestamp = header[0],
            HostName = header[1],
            AppName = header[2],
            ProcessId = header[3],
            MessageId = header[4],
            StructuredData = structuredData == Nil ? null : structuredData,
            Text = end == rest.Length ? default(ReadOnlyMemory<byte>?) : rest[(end + 1)..],
        };
    }

    // The five header fields, each followed by a space. A field that is "-" is left null.
    private static bool TryReadHeader(ref ReadOnlyMemory<byte> rest, out string?[] fields, out string reason)
    {
        ReadOnlySpan<(string Reason, int Longest)> shapes =
            [("bad timestamp", 32), ("bad host name", 255), ("bad app name", 48), ("bad process ID", 128), ("bad message ID", 32)];
        fields = new string?[shapes.Length];
        reason = string.Empty;
        for (var index = 0; index < shapes.Length; index++)
        {
            reason = shapes[index].Reason;
            if (!TryReadField(ref rest, shapes[index].Longest, out var field) || (index == 0 && !IsTimestamp(field)))
            {
                return false;
            }

            fields[index] = field == Nil ? null : field;
        }

        return true;
    }

    // 1 to longest printable US-ASCII characters, then the space that ends them.
    private static bool TryReadField(ref ReadOnlyMemory<byte> rest, int longest, out string field)
    {
        var length = rest.Span.IndexOf((byte)' ');
        if (length < 1 || length > longest || rest.Span[..length].ContainsAnyExceptInRange((byte)'!', (byte)'~'))
        {
            field = string.Empty;
            return false;
        }

        field = Encoding.ASCII.GetString(rest.Span[..length]);
        rest = rest[(length + 1)..];
        return true;
    }

    private static bool IsTimestamp(string field) => field == Nil || SyslogTimestamps.IsRfc5424(field);
}
