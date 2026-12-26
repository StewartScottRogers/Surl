using System.Text;
using System.Text.Unicode;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>Reads RFC 5424 section 6.3's <c>STRUCTURED-DATA</c> and what must follow it: a space or the end.</summary>
internal static class StructuredDataReader
{
    private const string Bad = "bad structured data";
    private const int LongestName = 32;

    /// <summary>
    /// Reads the structured data at the start of <paramref name="bytes"/> and returns its length;
    /// <paramref name="reason"/> says why it cannot be read, and is <see langword="null"/> when it can.
    /// </summary>
    public static int Read(ReadOnlySpan<byte> bytes, out string? reason)
    {
        var position = 0;
        reason = null;
        if (bytes.StartsWith("-"u8))
        {
            position = 1;
        }
        else
        {
            reason = ReadElements(bytes, ref position);
        }

        if (reason is null && position < bytes.Length && bytes[position] != ' ')
        {
            reason = Bad;
        }

        return position;
    }

    private static string? ReadElements(ReadOnlySpan<byte> bytes, ref int position)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        do
        {
            if (!TryTake(bytes, ref position, '[') || !TryReadName(bytes, ref position, out var identifier))
            {
                return Bad;
            }

            if (!identifiers.Add(identifier))
            {
                return "structured data ID repeated";
            }

            if (!TryReadParameters(bytes, ref position))
            {
                return Bad;
            }
        }
        while (position < bytes.Length && bytes[position] == '[');

        return null;
    }

    // *(SP PARAM-NAME "=" %d34 PARAM-VALUE %d34) "]"
    private static bool TryReadParameters(ReadOnlySpan<byte> bytes, ref int position)
    {
        while (TryTake(bytes, ref position, ' '))
        {
            if (!TryReadName(bytes, ref position, out _)
                || !TryTake(bytes, ref position, '=')
                || !TryTake(bytes, ref position, '"')
                || !TryReadValue(bytes, ref position))
            {
                return false;
            }
        }

        return TryTake(bytes, ref position, ']');
    }

    // 1 to 32 printable US-ASCII characters except '=', SP, ']' and '"'.
    private static bool TryReadName(ReadOnlySpan<byte> bytes, ref int position, out string name)
    {
        var start = position;
        while (position < bytes.Length && bytes[position] is > (byte)' ' and <= (byte)'~' and not ((byte)'=' or (byte)']' or (byte)'"'))
        {
            position++;
        }

        name = Encoding.ASCII.GetString(bytes[start..position]);
        return name.Length is >= 1 and <= LongestName;
    }

    // The value and its closing quote. '\' takes a following '"', '\' or ']' with it; before
    // anything else it is an ordinary byte (section 6.3.3). A bare ']' is not allowed.
    private static bool TryReadValue(ReadOnlySpan<byte> bytes, ref int position)
    {
        var start = position;
        while (position < bytes.Length && bytes[position] is not ((byte)'"' or (byte)']'))
        {
            var escapes = bytes[position] == '\\' && position + 1 < bytes.Length && bytes[position + 1] is (byte)'"' or (byte)'\\' or (byte)']';
            position += escapes ? 2 : 1;
        }

        var value = bytes[start..position];
        return TryTake(bytes, ref position, '"') && Utf8.IsValid(value);
    }

    private static bool TryTake(ReadOnlySpan<byte> bytes, ref int position, char expected)
    {
        if (position >= bytes.Length || bytes[position] != expected)
        {
            return false;
        }

        position++;
        return true;
    }
}
