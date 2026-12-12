namespace Surl.Compression;

/// <summary>
/// Writes a Brotli stream's bits in the order RFC 7932 section 1.5.1 packs them: bytes in order, each
/// from its least significant bit, and a value's own bits least significant first. A prefix code's bits go
/// one at a time, the first being the code's most significant (<see cref="WriteCode"/>).
/// </summary>
internal sealed class BrotliBitWriter
{
    private readonly List<byte> bytes = [];
    private ulong pending;
    private int pendingBits;

    /// <summary>Writes the low <paramref name="count"/> bits (at most 24) of <paramref name="value"/>, the lowest first.</summary>
    public void WriteBits(int value, int count)
    {
        pending |= (ulong)(uint)value << pendingBits;
        pendingBits += count;
        while (pendingBits >= 8)
        {
            bytes.Add((byte)pending);
            pending >>= 8;
            pendingBits -= 8;
        }
    }

    /// <summary>Writes a prefix code of <paramref name="length"/> bits, its most significant bit first.</summary>
    public void WriteCode(int code, int length)
    {
        for (int bit = length - 1; bit >= 0; bit--)
        {
            WriteBits((code >> bit) & 1, 1);
        }
    }

    /// <summary>The bytes written, the last one padded with zero bits.</summary>
    public byte[] ToArray()
    {
        List<byte> result = [.. bytes];
        if (pendingBits > 0)
        {
            result.Add((byte)pending);
        }

        return [.. result];
    }
}
