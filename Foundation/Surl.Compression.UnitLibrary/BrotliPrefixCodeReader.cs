using System.Numerics;

namespace Surl.Compression;

/// <summary>Reads a prefix code from the stream: a simple one (RFC 7932 section 3.4) or a complex one (section 3.5).</summary>
internal static class BrotliPrefixCodeReader
{
    private const int SimpleCodeMarker = 1;
    private const int CodeLengthSymbolCount = 18;
    private const int CodeLengthSpace = 32;

    /// <summary>The order the code length code's own lengths come in (section 3.5).</summary>
    private static readonly int[] CodeLengthOrder = [1, 2, 3, 4, 0, 5, 17, 6, 16, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    /// <summary>The code lengths of a simple code's symbols, by how many symbols it has (the fourth's tree-select bit is added).</summary>
    private static readonly int[][] SimpleCodeLengths = [[1], [1, 1], [1, 2, 2], [2, 2, 2, 2], [1, 2, 3, 3]];

    /// <summary>Reads a prefix code over an alphabet of <paramref name="alphabetSize"/> symbols (at least 2).</summary>
    public static BrotliPrefixCode Read(BrotliBitReader reader, int alphabetSize)
    {
        int skipped = reader.ReadBits(2);
        return skipped == SimpleCodeMarker
            ? ReadSimple(reader, alphabetSize)
            : ReadComplex(reader, alphabetSize, skipped);
    }

    private static BrotliPrefixCode ReadSimple(BrotliBitReader reader, int alphabetSize)
    {
        int symbolCount = reader.ReadBits(2) + 1;
        int symbolBits = BitOperations.Log2((uint)(alphabetSize - 1)) + 1;
        int[] symbols = new int[symbolCount];
        for (int index = 0; index < symbolCount; index++)
        {
            symbols[index] = reader.ReadBits(symbolBits);
            if (symbols[index] >= alphabetSize || Array.IndexOf(symbols, symbols[index]) != index)
            {
                throw DecompressionRefusedException.Malformed("a simple prefix code names a symbol outside its alphabet or twice");
            }
        }

        int treeSelect = symbolCount == 4 ? reader.ReadBit() : 0;
        int[] shapes = SimpleCodeLengths[symbolCount - 1 + treeSelect];
        int[] lengths = new int[alphabetSize];
        for (int index = 0; index < symbolCount; index++)
        {
            lengths[symbols[index]] = shapes[index];
        }

        return BrotliPrefixCode.FromLengths(lengths, loneSymbolAllowed: true);
    }

    private static BrotliPrefixCode ReadComplex(BrotliBitReader reader, int alphabetSize, int skipped)
    {
        BrotliPrefixCode lengthCode = ReadCodeLengthCode(reader, skipped);
        BrotliCodeLengthAccumulator accumulator = new(alphabetSize);
        while (accumulator.WantsMore)
        {
            accumulator.Take(lengthCode.ReadSymbol(reader), reader);
        }

        return BrotliPrefixCode.FromLengths(accumulator.Lengths, loneSymbolAllowed: false);
    }

    private static BrotliPrefixCode ReadCodeLengthCode(BrotliBitReader reader, int skipped)
    {
        int[] lengths = new int[CodeLengthSymbolCount];
        int space = CodeLengthSpace;
        for (int index = skipped; index < CodeLengthSymbolCount && space > 0; index++)
        {
            int length = ReadCodeLengthCodeLength(reader);
            lengths[CodeLengthOrder[index]] = length;
            space -= length == 0 ? 0 : CodeLengthSpace >> length;
        }

        // Lengths of at most 5 bits fill the 15-bit space exactly when they fill the 5-bit one.
        return BrotliPrefixCode.FromLengths(lengths, loneSymbolAllowed: true);
    }

    /// <summary>The fixed variable-length code of section 3.5 giving a code length code's length, 0 to 5.</summary>
    private static int ReadCodeLengthCodeLength(BrotliBitReader reader)
    {
        int first = reader.ReadBits(2);
        if (first < 3)
        {
            return first == 0 ? 0 : first == 1 ? 4 : 3;
        }

        return reader.ReadBit() == 0 ? 2 : reader.ReadBit() == 0 ? 1 : 5;
    }
}
