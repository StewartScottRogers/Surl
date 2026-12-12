namespace Surl.Compression;

/// <summary>
/// Decodes a Brotli stream (RFC 7932), optionally one whose copies reach into a raw dictionary
/// that precedes the stream, as the shared Brotli format of RFC 9841 section 3.2 allows and the
/// <c>dcb</c> content coding of RFC 9842 uses. It reads what any Brotli encoder writes: its
/// meta-blocks (compressed, uncompressed and metadata), prefix codes, context maps, block types,
/// the built-in static dictionary with its 121 transformations, and window sizes of 10 to 24 bits.
/// </summary>
/// <remarks>
/// Not read: the large-window stream header and custom static dictionaries (both RFC 9841), and
/// the framing format. A large-window header is refused as malformed. Bytes after the end of the
/// stream are refused as malformed, so a body that is more than one stream does not pass unnoticed.
/// The decoder holds the whole output in memory, so <c>outputBound</c> is also its memory bound.
/// </remarks>
public static class BrotliCompoundDictionaryDecoder
{
    private const int MetadataLengthCode = 3;
    private const int ShortestLengthNibbles = 4;

    /// <summary>
    /// Decodes <paramref name="input"/>, writing at most <paramref name="outputBound"/> bytes: more is
    /// <see cref="DecompressionOutcome.OutputBoundPassed"/>, and anything that breaks the format (a stream that
    /// ends early, a bad prefix code, a distance past the window, the dictionary and the static words, or a
    /// transform that does not exist, bytes after the stream) is <see cref="DecompressionOutcome.Malformed"/>.
    /// </summary>
    /// <remarks>
    /// A non-empty <paramref name="dictionary"/> is a raw LZ77 dictionary (RFC 9841 section 3.2): its bytes lie
    /// just before the stream's first byte, so a distance past the window and no further than the window plus the
    /// dictionary's length copies from it. It is not part of the output and does not count against the bound.
    /// Without it, such a distance is a reference to the static dictionary.
    /// </remarks>
    public static DecompressionResult Decode(ReadOnlySpan<byte> input, int outputBound, ReadOnlySpan<byte> dictionary = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(outputBound);
        try
        {
            return DecompressionResult.Decompressed(DecodeOrRefuse(input.ToArray(), outputBound, dictionary.ToArray()));
        }
        catch (DecompressionRefusedException refusal)
        {
            return refusal.ToResult();
        }
    }

    private static byte[] DecodeOrRefuse(byte[] input, int outputBound, byte[] dictionary)
    {
        BrotliBitReader reader = new(input);
        long windowSize = (1L << ReadWindowBits(reader)) - 16;
        BoundedDecompressionOutput output = new(outputBound, DecompressionOutcome.OutputBoundPassed, "the stream decodes to more than the output bound");
        BrotliCommandDecoder commands = new(output, windowSize, dictionary);
        bool isLast;
        do
        {
            isLast = ReadMetaBlock(reader, output, commands);
        }
        while (!isLast);

        reader.ReadPaddingToByteBoundary();
        if (reader.RemainingBits != 0)
        {
            throw DecompressionRefusedException.Malformed("bytes follow the end of the stream");
        }

        return output.ToArray();
    }

    /// <summary>Reads WBITS (RFC 7932 section 9.1); the large-window pattern of RFC 9841 section 6 is refused.</summary>
    private static int ReadWindowBits(BrotliBitReader reader)
    {
        if (reader.ReadBit() == 0)
        {
            return 16;
        }

        int high = reader.ReadBits(3);
        if (high != 0)
        {
            return 17 + high;
        }

        int low = reader.ReadBits(3);
        return low switch
        {
            0 => 17,
            1 => throw DecompressionRefusedException.Malformed("the window size is the invalid or the large-window pattern"),
            _ => 8 + low,
        };
    }

    /// <summary>Decodes one meta-block (section 9.2) and says whether it was the last.</summary>
    private static bool ReadMetaBlock(BrotliBitReader reader, BoundedDecompressionOutput output, BrotliCommandDecoder commands)
    {
        bool isLast = reader.ReadBit() == 1;
        if (isLast && reader.ReadBit() == 1)
        {
            return true;
        }

        int lengthCode = reader.ReadBits(2);
        if (lengthCode == MetadataLengthCode)
        {
            SkipMetadata(reader);
            return isLast;
        }

        int length = ReadLength(reader, ShortestLengthNibbles + lengthCode);
        if (length > output.Remaining)
        {
            throw new DecompressionRefusedException(DecompressionOutcome.OutputBoundPassed, "a meta-block is longer than the output bound allows");
        }

        if (!isLast && reader.ReadBit() == 1)
        {
            reader.ReadPaddingToByteBoundary();
            output.Append(reader.ReadBytes(length));
        }
        else
        {
            commands.Decode(reader, BrotliCompressedMetaBlock.Read(reader), length);
        }

        return isLast;
    }

    /// <summary>Reads MLEN - 1 in <paramref name="nibbles"/> nibbles and gives MLEN; a longer form whose last nibble is 0 is refused.</summary>
    private static int ReadLength(BrotliBitReader reader, int nibbles)
    {
        int value = reader.ReadBits(nibbles * 4);
        if (nibbles > ShortestLengthNibbles && value >> ((nibbles - 1) * 4) == 0)
        {
            throw DecompressionRefusedException.Malformed("a meta-block length is written with a leading zero nibble");
        }

        return value + 1;
    }

    /// <summary>Skips a metadata meta-block, which is not part of the data (section 9.2).</summary>
    private static void SkipMetadata(BrotliBitReader reader)
    {
        if (reader.ReadBit() != 0)
        {
            throw DecompressionRefusedException.Malformed("a metadata meta-block's reserved bit is set");
        }

        int lengthBytes = reader.ReadBits(2);
        int length = lengthBytes == 0 ? 0 : reader.ReadBits(lengthBytes * 8) + 1;
        if (lengthBytes > 1 && (length - 1) >> ((lengthBytes - 1) * 8) == 0)
        {
            throw DecompressionRefusedException.Malformed("a metadata length is written with a leading zero byte");
        }

        reader.ReadPaddingToByteBoundary();
        reader.ReadBytes(length);
    }
}
