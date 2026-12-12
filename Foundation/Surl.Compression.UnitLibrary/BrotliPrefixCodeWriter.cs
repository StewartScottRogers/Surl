using System.Numerics;

namespace Surl.Compression;

/// <summary>
/// A prefix code over one alphabet, built from symbol counts, that writes its own description (RFC 7932
/// sections 3.4 and 3.5) and then its symbols. A code with at most one used symbol is a lone code: a simple
/// prefix code with one symbol, which writes no bits per symbol (section 3.4).
/// </summary>
internal sealed class BrotliPrefixCodeWriter
{
    private const int CodeLengthCodeMaximumLength = 5;
    private const int CodeLengthSymbolCount = 18;
    private const int CodeLengthSpace = 32;
    private const int RepeatZeroSymbol = 17;
    private const int RepeatZeroExtraBits = 3;
    private const int ShortestRepeat = 3;
    private const int LongestRepeat = 10;

    /// <summary>The longest code length a literal, insert-and-copy or distance code may have (section 3.5: lengths 0 to 15).</summary>
    public const int DataCodeMaximumLength = 15;

    /// <summary>The order the code length code's own lengths come in (section 3.5).</summary>
    private static readonly int[] CodeLengthOrder = [1, 2, 3, 4, 0, 5, 17, 6, 16, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    /// <summary>The fixed variable-length code of section 3.5, by the length 0 to 5 it gives: the value and its bit count.</summary>
    private static readonly (int Value, int Bits)[] CodeLengthCodeLengthCodes = [(0, 2), (7, 4), (3, 3), (2, 2), (1, 2), (15, 4)];

    private readonly int[] lengths;
    private readonly int[] codes;
    private readonly bool isLone;
    private readonly int loneSymbol;

    private BrotliPrefixCodeWriter(int[] lengths, bool isLone, int loneSymbol)
    {
        this.lengths = lengths;
        this.isLone = isLone;
        this.loneSymbol = loneSymbol;
        codes = BrotliHuffmanLengths.CanonicalCodes(lengths);
    }

    /// <summary>
    /// The prefix code for the symbols <paramref name="counts"/> says occur, none longer than
    /// <paramref name="maximumLength"/> bits; with no used symbol, symbol 0 is the lone one.
    /// </summary>
    public static BrotliPrefixCodeWriter ForCounts(long[] counts, int maximumLength)
    {
        if (counts.Count(count => count > 0) > 1)
        {
            return new BrotliPrefixCodeWriter(BrotliHuffmanLengths.Build(counts, maximumLength), false, 0);
        }

        int symbol = Math.Max(Array.FindIndex(counts, count => count > 0), 0);
        int[] loneLengths = new int[counts.Length];
        loneLengths[symbol] = 1;
        return new BrotliPrefixCodeWriter(loneLengths, true, symbol);
    }

    /// <summary>Writes the description of this code as one of a meta-block's three kinds of prefix code.</summary>
    public void WriteDescription(BrotliBitWriter writer)
    {
        if (isLone)
        {
            int symbolBits = BitOperations.Log2((uint)(lengths.Length - 1)) + 1;
            writer.WriteBits(1, 2);
            writer.WriteBits(0, 2);
            writer.WriteBits(loneSymbol, symbolBits);
            return;
        }

        List<(int Symbol, int ExtraValue)> sequence = CodeLengthSequence();
        long[] sequenceCounts = new long[CodeLengthSymbolCount];
        foreach ((int symbol, _) in sequence)
        {
            sequenceCounts[symbol]++;
        }

        BrotliPrefixCodeWriter codeLengthCode = ForCounts(sequenceCounts, CodeLengthCodeMaximumLength);
        writer.WriteBits(0, 2);
        codeLengthCode.WriteAsCodeLengthCode(writer);
        foreach ((int symbol, int extraValue) in sequence)
        {
            codeLengthCode.WriteSymbol(writer, symbol);
            if (symbol == RepeatZeroSymbol)
            {
                writer.WriteBits(extraValue, RepeatZeroExtraBits);
            }
        }
    }

    /// <summary>Writes <paramref name="symbol"/>; a lone code writes nothing.</summary>
    public void WriteSymbol(BrotliBitWriter writer, int symbol)
    {
        if (!isLone)
        {
            writer.WriteCode(codes[symbol], lengths[symbol]);
        }
    }

    /// <summary>Writes the lengths of this code, as the code length code's own, in the order of section 3.5 until they fill the space.</summary>
    private void WriteAsCodeLengthCode(BrotliBitWriter writer)
    {
        int space = CodeLengthSpace;
        for (int index = 0; index < CodeLengthSymbolCount && space > 0; index++)
        {
            int length = lengths[CodeLengthOrder[index]];
            (int value, int bits) = CodeLengthCodeLengthCodes[length];
            writer.WriteBits(value, bits);
            space -= length == 0 ? 0 : CodeLengthSpace >> length;
        }
    }

    /// <summary>
    /// This code's lengths as code length symbols up to the last non-zero length: a length is its own symbol,
    /// and a run of three or more zeros is symbol 17 with its 3-bit count. A 17 never follows a 17 directly,
    /// because that would modify the earlier count (section 3.5).
    /// </summary>
    private List<(int Symbol, int ExtraValue)> CodeLengthSequence()
    {
        List<(int Symbol, int ExtraValue)> sequence = [];
        int last = Array.FindLastIndex(lengths, length => length > 0);
        int index = 0;
        while (index <= last)
        {
            if (lengths[index] != 0)
            {
                sequence.Add((lengths[index], 0));
                index++;
                continue;
            }

            int run = 0;
            while (lengths[index + run] == 0)
            {
                run++;
            }

            AddZeros(sequence, run);
            index += run;
        }

        return sequence;
    }

    private static void AddZeros(List<(int Symbol, int ExtraValue)> sequence, int count)
    {
        int remaining = count;
        while (remaining >= ShortestRepeat)
        {
            int take = Math.Min(remaining, LongestRepeat);
            sequence.Add((RepeatZeroSymbol, take - ShortestRepeat));
            remaining -= take;
            if (remaining > 0)
            {
                sequence.Add((0, 0));
                remaining--;
            }
        }

        for (; remaining > 0; remaining--)
        {
            sequence.Add((0, 0));
        }
    }
}
