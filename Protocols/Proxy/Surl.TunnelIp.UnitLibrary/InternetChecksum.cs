namespace Surl.TunnelIp;

/// <summary>
/// The Internet checksum of RFC 1071: the ones' complement of the ones' complement sum of 16-bit big-endian words,
/// an odd last byte padded with a zero byte on its right.
/// </summary>
public static class InternetChecksum
{
    /// <summary>Adds the words of <paramref name="bytes"/> to <paramref name="sum"/> without folding the carries.</summary>
    /// <param name="bytes">The bytes to add; at most 65,535 so the sum cannot overflow.</param>
    /// <param name="sum">The sum so far (a pseudo-header's, for instance); 0 to begin.</param>
    /// <returns>The new, unfolded sum.</returns>
    public static uint Add(ReadOnlySpan<byte> bytes, uint sum)
    {
        var index = 0;
        for (; index + 1 < bytes.Length; index += 2)
        {
            sum += (uint)((bytes[index] << 8) | bytes[index + 1]);
        }

        if (index < bytes.Length)
        {
            sum += (uint)(bytes[index] << 8);
        }

        return sum;
    }

    /// <summary>Folds the carries of <paramref name="sum"/> back in and complements it.</summary>
    /// <param name="sum">An unfolded sum from <see cref="Add"/>.</param>
    /// <returns>The checksum; 0 when the summed bytes included a correct checksum.</returns>
    public static ushort Finish(uint sum)
    {
        while (sum >> 16 != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        return (ushort)~sum;
    }

    /// <summary>The checksum of <paramref name="bytes"/> alone.</summary>
    /// <param name="bytes">The bytes to cover; a checksum field inside them counts as part of the data.</param>
    /// <returns>The checksum, which is 0 for bytes whose own checksum field is correct.</returns>
    public static ushort Compute(ReadOnlySpan<byte> bytes) => Finish(Add(bytes, 0));
}
