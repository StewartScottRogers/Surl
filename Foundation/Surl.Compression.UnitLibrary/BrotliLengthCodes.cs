namespace Surl.Compression;

/// <summary>
/// The code-to-length tables of RFC 7932: insert lengths and copy lengths (section 5) and block counts
/// (section 6). Each code has a count of extra bits and a base, and a base is the one before it plus
/// two to the power of that code's extra bits, so only the extra bits are written out.
/// </summary>
internal static class BrotliLengthCodes
{
    private static readonly int[] InsertExtraBits = [0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10, 12, 14, 24];

    private static readonly int[] CopyExtraBits = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10, 24];

    private static readonly int[] BlockCountExtraBits = [2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 7, 8, 9, 10, 11, 12, 13, 24];

    private static readonly int[] InsertBases = Bases(InsertExtraBits, 0);

    private static readonly int[] CopyBases = Bases(CopyExtraBits, 2);

    private static readonly int[] BlockCountBases = Bases(BlockCountExtraBits, 1);

    /// <summary>Which insert code range (0, 8 or 16 added to the low three bits), by 64-symbol cell of the insert-and-copy alphabet.</summary>
    private static readonly int[] InsertRangeByCell = [0, 0, 0, 0, 8, 8, 0, 16, 8, 16, 16];

    /// <summary>Which copy code range (0, 8 or 16 added to the low three bits), by 64-symbol cell of the insert-and-copy alphabet.</summary>
    private static readonly int[] CopyRangeByCell = [0, 8, 0, 8, 0, 8, 16, 0, 16, 8, 16];

    /// <summary>The 64-symbol cell (all of them with an explicit distance), by insert range then copy range, each 0, 8 or 16 divided by 8.</summary>
    private static readonly int[][] CellByRanges = [[2, 3, 6], [4, 5, 8], [7, 9, 10]];

    /// <summary>The size of the block count alphabet.</summary>
    public const int BlockCountSymbolCount = 26;

    /// <summary>The size of the insert-and-copy length alphabet.</summary>
    public const int InsertAndCopySymbolCount = 704;

    /// <summary>The first insert-and-copy symbol that does not mean "reuse the last distance".</summary>
    public const int FirstSymbolWithDistance = 128;

    /// <summary>Reads a block count: the block count code from <paramref name="countCode"/> and its extra bits.</summary>
    public static int ReadBlockCount(BrotliBitReader reader, BrotliPrefixCode countCode)
    {
        int symbol = countCode.ReadSymbol(reader);
        return BlockCountBases[symbol] + reader.ReadBits(BlockCountExtraBits[symbol]);
    }

    /// <summary>The insert length and copy length an insert-and-copy symbol stands for, reading their extra bits (insert first).</summary>
    public static (int InsertLength, int CopyLength) ReadInsertAndCopyLengths(BrotliBitReader reader, int symbol)
    {
        int cell = symbol >> 6;
        int insertCode = InsertRangeByCell[cell] + ((symbol >> 3) & 7);
        int copyCode = CopyRangeByCell[cell] + (symbol & 7);
        int insertLength = InsertBases[insertCode] + reader.ReadBits(InsertExtraBits[insertCode]);
        int copyLength = CopyBases[copyCode] + reader.ReadBits(CopyExtraBits[copyCode]);
        return (insertLength, copyLength);
    }

    /// <summary>The insert-and-copy symbol (with explicit distance) for the two lengths, and the extra bits that finish them (insert first).</summary>
    public static (int Symbol, int InsertExtraBits, int InsertExtraValue, int CopyExtraBits, int CopyExtraValue) EncodeInsertAndCopy(int insertLength, int copyLength)
    {
        int insertCode = CodeFor(InsertBases, insertLength);
        int copyCode = CodeFor(CopyBases, copyLength);
        int cell = CellByRanges[insertCode >> 3][copyCode >> 3];
        int symbol = (cell << 6) + ((insertCode & 7) << 3) + (copyCode & 7);
        return (symbol, InsertExtraBits[insertCode], insertLength - InsertBases[insertCode], CopyExtraBits[copyCode], copyLength - CopyBases[copyCode]);
    }

    private static int CodeFor(int[] bases, int length)
    {
        int code = bases.Length - 1;
        while (bases[code] > length)
        {
            code--;
        }

        return code;
    }

    private static int[] Bases(int[] extraBits, int first)
    {
        int[] bases = new int[extraBits.Length];
        bases[0] = first;
        for (int code = 1; code < bases.Length; code++)
        {
            bases[code] = bases[code - 1] + (1 << extraBits[code - 1]);
        }

        return bases;
    }
}
