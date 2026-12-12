namespace Surl.Compression;

/// <summary>
/// Reads a Brotli stream's bits in the order RFC 7932 section 1.5.1 packs them: bytes in order, each
/// from its least significant bit, and a value's own bits least significant first. A prefix code's
/// bits come one at a time, the first being the code's most significant. Reading past the end of the
/// input is refused as malformed.
/// </summary>
internal sealed class BrotliBitReader(byte[] bytes)
{
    private long bitPosition;

    /// <summary>The bits not yet read.</summary>
    public long RemainingBits => (bytes.Length * 8L) - bitPosition;

    /// <summary>Reads one bit.</summary>
    public int ReadBit() => ReadBits(1);

    /// <summary>Reads <paramref name="count"/> bits (at most 24) as one integer, the first bit read being its lowest.</summary>
    public int ReadBits(int count)
    {
        if (count > RemainingBits)
        {
            throw DecompressionRefusedException.Malformed("the input ends inside a value");
        }

        int value = 0;
        int taken = 0;
        while (taken < count)
        {
            int offset = (int)(bitPosition & 7);
            int take = Math.Min(8 - offset, count - taken);
            value |= ((bytes[bitPosition >> 3] >> offset) & ((1 << take) - 1)) << taken;
            bitPosition += take;
            taken += take;
        }

        return value;
    }

    /// <summary>Reads up to the next byte boundary, refusing as malformed any of those bits that is set.</summary>
    public void ReadPaddingToByteBoundary()
    {
        int padding = (int)((8 - (bitPosition & 7)) & 7);
        if (ReadBits(padding) != 0)
        {
            throw DecompressionRefusedException.Malformed("a padding bit is not zero");
        }
    }

    /// <summary>Reads <paramref name="count"/> whole bytes; the reader must be on a byte boundary.</summary>
    public ReadOnlySpan<byte> ReadBytes(long count)
    {
        if (count > RemainingBits / 8)
        {
            throw DecompressionRefusedException.Malformed("the input ends inside a byte run");
        }

        int start = (int)(bitPosition >> 3);
        bitPosition += count * 8;
        return bytes.AsSpan(start, (int)count);
    }
}
