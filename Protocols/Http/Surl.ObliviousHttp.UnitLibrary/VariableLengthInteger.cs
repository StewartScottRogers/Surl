using System.Numerics;

namespace Surl.ObliviousHttp;

/// <summary>
/// The variable-length integer of RFC 9000 section 16, which Binary HTTP (RFC 9292 section 3) uses for every length, status
/// code and framing indicator: the two high bits of the first byte say whether it takes 1, 2, 4 or 8 bytes.
/// </summary>
public static class VariableLengthInteger
{
    /// <summary>The largest value one can hold, 2^62 - 1.</summary>
    public const ulong MaxValue = (1UL << 62) - 1;

    /// <summary>Reads one integer from the start of <paramref name="source"/>, in whatever width it was written.</summary>
    /// <param name="source">The bytes to read from.</param>
    /// <param name="value">The integer, or 0 when there are too few bytes.</param>
    /// <param name="bytesRead">How many bytes it took, or 0 when there are too few bytes.</param>
    /// <returns><see langword="true"/> when a whole integer was there.</returns>
    public static bool TryRead(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;
        if (source.IsEmpty)
        {
            return false;
        }

        var width = 1 << (source[0] >> 6);
        if (source.Length < width)
        {
            return false;
        }

        var result = (ulong)(source[0] & 0x3F);
        for (var index = 1; index < width; index++)
        {
            result = (result << 8) | source[index];
        }

        value = result;
        bytesRead = width;
        return true;
    }

    /// <summary>How many bytes the shortest encoding of <paramref name="value"/> takes.</summary>
    /// <param name="value">The integer, at most <see cref="MaxValue"/>.</param>
    /// <returns>1, 2, 4 or 8.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is above <see cref="MaxValue"/>.</exception>
    public static int EncodedLength(ulong value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxValue);
        return value switch
        {
            <= 63 => 1,
            <= 16383 => 2,
            <= 1073741823 => 4,
            _ => 8,
        };
    }

    /// <summary>Writes <paramref name="value"/> to <paramref name="destination"/> in its shortest encoding.</summary>
    /// <param name="destination">Where the bytes go.</param>
    /// <param name="value">The integer, at most <see cref="MaxValue"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is above <see cref="MaxValue"/>.</exception>
    public static void Write(Stream destination, ulong value)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var width = EncodedLength(value);
        Span<byte> buffer = stackalloc byte[8];
        var remaining = value;
        for (var index = width - 1; index >= 0; index--)
        {
            buffer[index] = (byte)remaining;
            remaining >>= 8;
        }

        buffer[0] |= (byte)(BitOperations.Log2((uint)width) << 6);
        destination.Write(buffer[..width]);
    }
}
