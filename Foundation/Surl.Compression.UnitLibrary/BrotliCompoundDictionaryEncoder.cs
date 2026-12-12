namespace Surl.Compression;

/// <summary>
/// Writes a Brotli stream (RFC 7932) whose copies may reach into a raw dictionary that precedes it, as RFC 9841
/// section 3.2 defines and the <c>dcb</c> content coding of RFC 9842 uses. The stream is one compressed meta-block
/// with one block type per category, NPOSTFIX and NDIRECT 0 and context mode 0, so its three prefix codes are plain
/// Huffman codes over the whole input. It never refers to the built-in static dictionary: every distance is at
/// most the output so far plus the dictionary's length, and the window holds the whole input.
/// </summary>
/// <remarks>
/// The output is the same on every run. The window is the smallest of 10 to 24 bits that holds dictionary plus
/// input, so their sum is at most 16 MiB less 16 bytes, else <see cref="ArgumentException"/>. Memory is the sum
/// plus 12 bytes per command, at worst a command for every four bytes. A copy from the dictionary never runs on past
/// its end. With no dictionary the stream is plain Brotli any decoder reads.
/// </remarks>
public static class BrotliCompoundDictionaryEncoder
{
    /// <summary>The most dictionary plus input the largest window, 24 bits, holds: 2^24 less the 16 bytes a window loses (RFC 7932 section 9.1).</summary>
    public const int MaximumInputAndDictionaryLength = (1 << 24) - 16;

    private const int SmallestWindowBits = 10;
    private const int LargestWindowBits = 24;

    /// <summary>Encodes <paramref name="input"/> as a Brotli stream that may copy from <paramref name="dictionary"/>.</summary>
    /// <exception cref="ArgumentException">Dictionary plus input is longer than <see cref="MaximumInputAndDictionaryLength"/>.</exception>
    public static byte[] Encode(ReadOnlySpan<byte> input, ReadOnlySpan<byte> dictionary = default)
    {
        long sum = (long)input.Length + dictionary.Length;
        if (sum > MaximumInputAndDictionaryLength)
        {
            throw new ArgumentException("The dictionary and the input together are longer than the 16 MiB window allows.", nameof(input));
        }

        BrotliBitWriter writer = new();
        WriteWindowBits(writer, WindowBitsFor(sum));
        if (input.Length == 0)
        {
            writer.WriteBits(3, 2);
            return writer.ToArray();
        }

        byte[] joined = new byte[sum];
        dictionary.CopyTo(joined);
        input.CopyTo(joined.AsSpan(dictionary.Length));
        WriteMetaBlock(writer, joined, dictionary.Length, BrotliMatchPlanner.Plan(joined, dictionary.Length));
        return writer.ToArray();
    }

    private static int WindowBitsFor(long sum)
    {
        int bits = SmallestWindowBits;
        while (bits < LargestWindowBits && (1L << bits) - 16 < sum)
        {
            bits++;
        }

        return bits;
    }

    /// <summary>Writes WBITS (RFC 7932 section 9.1) for 10 to 24 bits; 16 is the one-bit form, 17 the seven-bit one.</summary>
    private static void WriteWindowBits(BrotliBitWriter writer, int windowBits)
    {
        if (windowBits == 16)
        {
            writer.WriteBits(0, 1);
            return;
        }

        writer.WriteBits(1, 1);
        if (windowBits == 17)
        {
            writer.WriteBits(0, 6);
        }
        else if (windowBits > 17)
        {
            writer.WriteBits(windowBits - 17, 3);
        }
        else
        {
            writer.WriteBits(0, 3);
            writer.WriteBits(windowBits - 8, 3);
        }
    }

    private static void WriteMetaBlock(BrotliBitWriter writer, byte[] joined, int dictionaryLength, List<BrotliCommand> commands)
    {
        WriteMetaBlockHeader(writer, joined.Length - dictionaryLength);
        long[] literalCounts = new long[256];
        long[] commandCounts = new long[BrotliLengthCodes.InsertAndCopySymbolCount];
        long[] distanceCounts = new long[64];
        int cursor = dictionaryLength;
        foreach (BrotliCommand command in commands)
        {
            for (int index = 0; index < command.InsertLength; index++)
            {
                literalCounts[joined[cursor + index]]++;
            }

            commandCounts[EncodeLengths(command).Symbol]++;
            if (command.CopyLength > 0)
            {
                distanceCounts[BrotliDistanceRing.EncodeExplicit(command.Distance).Symbol]++;
            }

            cursor += command.InsertLength + command.CopyLength;
        }

        BrotliPrefixCodeWriter literalCode = BrotliPrefixCodeWriter.ForCounts(literalCounts, BrotliPrefixCodeWriter.DataCodeMaximumLength);
        BrotliPrefixCodeWriter commandCode = BrotliPrefixCodeWriter.ForCounts(commandCounts, BrotliPrefixCodeWriter.DataCodeMaximumLength);
        BrotliPrefixCodeWriter distanceCode = BrotliPrefixCodeWriter.ForCounts(distanceCounts, BrotliPrefixCodeWriter.DataCodeMaximumLength);
        literalCode.WriteDescription(writer);
        commandCode.WriteDescription(writer);
        distanceCode.WriteDescription(writer);
        WriteCommands(writer, joined, dictionaryLength, commands, (literalCode, commandCode, distanceCode));
    }

    /// <summary>
    /// Writes ISLAST, ISLASTEMPTY, MNIBBLES and MLEN, then the thirteen zero bits that choose one block type for each
    /// category (3 bits), NPOSTFIX 0 and NDIRECT 0 (6), context mode 0 (2) and one literal tree and one distance tree (2).
    /// </summary>
    private static void WriteMetaBlockHeader(BrotliBitWriter writer, int length)
    {
        int lengthMinusOne = length - 1;
        int nibbles = lengthMinusOne < 1 << 16 ? 4 : lengthMinusOne < 1 << 20 ? 5 : 6;
        writer.WriteBits(1, 1);
        writer.WriteBits(0, 1);
        writer.WriteBits(nibbles - 4, 2);
        writer.WriteBits(lengthMinusOne, nibbles * 4);
        writer.WriteBits(0, 13);
    }

    private static void WriteCommands(
        BrotliBitWriter writer,
        byte[] joined,
        int dictionaryLength,
        List<BrotliCommand> commands,
        (BrotliPrefixCodeWriter Literal, BrotliPrefixCodeWriter Command, BrotliPrefixCodeWriter Distance) codes)
    {
        int cursor = dictionaryLength;
        foreach (BrotliCommand command in commands)
        {
            var lengths = EncodeLengths(command);
            codes.Command.WriteSymbol(writer, lengths.Symbol);
            writer.WriteBits(lengths.InsertExtraValue, lengths.InsertExtraBits);
            writer.WriteBits(lengths.CopyExtraValue, lengths.CopyExtraBits);
            for (int index = 0; index < command.InsertLength; index++)
            {
                codes.Literal.WriteSymbol(writer, joined[cursor + index]);
            }

            if (command.CopyLength > 0)
            {
                (int symbol, int extraBits, int extraValue) = BrotliDistanceRing.EncodeExplicit(command.Distance);
                codes.Distance.WriteSymbol(writer, symbol);
                writer.WriteBits(extraValue, extraBits);
            }

            cursor += command.InsertLength + command.CopyLength;
        }
    }

    /// <summary>The lengths of a command; an insert-only command ends the meta-block, so its copy length (ignored) is the shortest, 2.</summary>
    private static (int Symbol, int InsertExtraBits, int InsertExtraValue, int CopyExtraBits, int CopyExtraValue) EncodeLengths(BrotliCommand command) =>
        BrotliLengthCodes.EncodeInsertAndCopy(command.InsertLength, Math.Max(command.CopyLength, 2));
}
