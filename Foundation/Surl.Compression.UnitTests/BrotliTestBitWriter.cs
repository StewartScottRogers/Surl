namespace Surl.Compression;

/// <summary>
/// Writes bits as RFC 7932 section 1.5.1 packs them (bytes from their lowest bit, a value's own bits
/// lowest first), and the one-command streams the Brotli tests are written from by hand.
/// </summary>
internal sealed class BrotliTestBitWriter
{
    private readonly List<byte> bytes = [];
    private int bitCount;

    /// <summary>Writes the low <paramref name="count"/> bits of <paramref name="value"/>, lowest first.</summary>
    public BrotliTestBitWriter Write(int value, int count)
    {
        for (int bit = 0; bit < count; bit++)
        {
            if (bitCount % 8 == 0)
            {
                bytes.Add(0);
            }

            bytes[^1] |= (byte)(((value >> bit) & 1) << (bitCount % 8));
            bitCount++;
        }

        return this;
    }

    /// <summary>Pads with zero bits to the next byte boundary.</summary>
    public BrotliTestBitWriter PadToByte() => Write(0, (8 - (bitCount % 8)) % 8);

    /// <summary>Writes whole bytes; the writer must be on a byte boundary.</summary>
    public BrotliTestBitWriter WriteBytes(params byte[] values)
    {
        foreach (byte value in values)
        {
            Write(value, 8);
        }

        return this;
    }

    /// <summary>A simple prefix code (section 3.4) of one symbol, which then costs no bits to write.</summary>
    public BrotliTestBitWriter WriteLoneSymbolCode(int symbol, int symbolBits) => Write(1, 2).Write(0, 2).Write(symbol, symbolBits);

    /// <summary>
    /// A simple prefix code (section 3.4) of two to four symbols, in the order given; four use the tree
    /// of four 2-bit codes. Their codes are then written with <see cref="WriteCodeBits"/>.
    /// </summary>
    public BrotliTestBitWriter WriteSimpleCode(int symbolBits, params int[] symbols)
    {
        Write(1, 2).Write(symbols.Length - 1, 2);
        foreach (int symbol in symbols)
        {
            Write(symbol, symbolBits);
        }

        return symbols.Length == 4 ? Write(0, 1) : this;
    }

    /// <summary>Writes a prefix code's bits as the string gives them, first character first.</summary>
    public BrotliTestBitWriter WriteCodeBits(string bits)
    {
        foreach (char bit in bits)
        {
            Write(bit - '0', 1);
        }

        return this;
    }

    /// <summary>The bytes written, the last one padded with zero bits.</summary>
    public byte[] ToArray() => [.. bytes];

    /// <summary>
    /// A last meta-block of <paramref name="length"/> bytes with one block type in each category and one
    /// prefix code each: <paramref name="literalSymbol"/> for every literal, <paramref name="insertAndCopySymbol"/>
    /// for every command, and <paramref name="distanceSymbol"/> for every distance, whose coding has
    /// <paramref name="postfixBits"/> and <paramref name="directCodes"/>. <paramref name="writeCommand"/> writes the bits
    /// of the commands (extra bits, since the codes cost none). The window is 16 bits.
    /// </summary>
    public static byte[] OneCodeStream(
        int length,
        int literalSymbol,
        int insertAndCopySymbol,
        int distanceSymbol,
        int postfixBits,
        int directCodes,
        Action<BrotliTestBitWriter> writeCommand)
    {
        BrotliTestBitWriter writer = new();
        writer.Write(0, 1);
        WriteMetaBlockHeaderStart(writer, length);
        writer.Write(0, 3);
        writer.Write(postfixBits, 2).Write(directCodes >> postfixBits, 4);
        writer.Write(0, 2).Write(0, 1).Write(0, 1);
        writer.WriteLoneSymbolCode(literalSymbol, 8);
        writer.WriteLoneSymbolCode(insertAndCopySymbol, 10);
        int distanceAlphabet = 16 + directCodes + (48 << postfixBits);
        writer.WriteLoneSymbolCode(distanceSymbol, System.Numerics.BitOperations.Log2((uint)(distanceAlphabet - 1)) + 1);
        writeCommand(writer);
        return writer.ToArray();
    }

    /// <summary>ISLAST 1, ISLASTEMPTY 0, and the MLEN field in the fewest nibbles of 4 to 6.</summary>
    public static void WriteMetaBlockHeaderStart(BrotliTestBitWriter writer, int length)
    {
        writer.Write(1, 1).Write(0, 1).Write(0, 2).Write(length - 1, 16);
    }

    /// <summary>
    /// The distance symbol and extra bits that stand for <paramref name="distance"/> when there are no direct codes
    /// and no postfix bits (section 4), the inverse of what the decoder computes.
    /// </summary>
    public static (int Symbol, int ExtraBitCount, int ExtraBits) DistanceSymbolFor(long distance)
    {
        for (int symbol = 16; ; symbol++)
        {
            int coded = symbol - 16;
            int bits = 1 + (coded >> 1);
            long start = ((long)(2 + (coded & 1)) << bits) - 4 + 1;
            if (distance >= start && distance < start + (1L << bits))
            {
                return (symbol, bits, (int)(distance - start));
            }
        }
    }
}
