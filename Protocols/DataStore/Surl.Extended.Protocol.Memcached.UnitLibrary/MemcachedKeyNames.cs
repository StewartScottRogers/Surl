using System.Buffers;
using System.Globalization;
using System.Text;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>A key as a fault rule's path and an event name it (ADR-0234 decisions 8 and 9).</summary>
internal static class MemcachedKeyNames
{
    private const int MaxNameLength = 256;

    /// <summary>
    /// <paramref name="key"/> read as UTF-8, each byte that is not valid UTF-8 written <c>\xHH</c>,
    /// cut at 256 characters.
    /// </summary>
    public static string Of(ReadOnlySpan<byte> key)
    {
        var name = new StringBuilder();

        while (!key.IsEmpty)
        {
            var status = Rune.DecodeFromUtf8(key, out var rune, out var consumed);

            if (status == OperationStatus.Done)
            {
                name.Append(rune.ToString());
            }
            else
            {
                AppendEscaped(name, key[..consumed]);
            }

            key = key[consumed..];
        }

        return name.ToString(0, Math.Min(name.Length, MaxNameLength));
    }

    private static void AppendEscaped(StringBuilder name, ReadOnlySpan<byte> invalid)
    {
        foreach (var next in invalid)
        {
            name.Append(CultureInfo.InvariantCulture, $"\\x{next:X2}");
        }
    }
}
