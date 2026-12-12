namespace Surl.Compression;

/// <summary>
/// A canonical prefix code (RFC 7932 section 3.2) built from the length of each symbol's code: codes
/// of one length are consecutive in symbol order and shorter codes come first. A code of one symbol
/// has length 0 and reads no bits (section 3.4).
/// </summary>
internal sealed class BrotliPrefixCode
{
    /// <summary>The longest code length RFC 7932 allows.</summary>
    public const int MaximumLength = 15;

    private const int FullSpace = 1 << MaximumLength;

    private readonly int[] lengthCounts = new int[MaximumLength + 1];
    private readonly int[] symbolsByCode;
    private readonly int singleSymbol;

    private BrotliPrefixCode(int[] symbolsByCode, int singleSymbol)
    {
        this.symbolsByCode = symbolsByCode;
        this.singleSymbol = singleSymbol;
    }

    /// <summary>
    /// The code whose symbol <c>n</c> has code length <paramref name="lengths"/>[n] (0 for unused). Refuses as malformed
    /// a set of lengths that does not fill the code exactly (a Kraft sum other than 1); a lone symbol is
    /// the zero-length code only when <paramref name="loneSymbolAllowed"/>.
    /// </summary>
    public static BrotliPrefixCode FromLengths(int[] lengths, bool loneSymbolAllowed)
    {
        int used = lengths.Count(length => length != 0);
        if (used == 1 && loneSymbolAllowed)
        {
            return new BrotliPrefixCode([], Array.FindIndex(lengths, length => length != 0));
        }

        int space = FullSpace - lengths.Where(length => length != 0).Sum(length => FullSpace >> length);
        if (space != 0)
        {
            throw DecompressionRefusedException.Malformed("a prefix code's lengths do not fill the code");
        }

        int[] sorted = [.. Enumerable.Range(0, lengths.Length).Where(symbol => lengths[symbol] != 0).OrderBy(symbol => lengths[symbol])];
        BrotliPrefixCode code = new(sorted, -1);
        foreach (int symbol in sorted)
        {
            code.lengthCounts[lengths[symbol]]++;
        }

        return code;
    }

    /// <summary>Reads the next symbol: one bit at a time, most significant first, until a code matches.</summary>
    public int ReadSymbol(BrotliBitReader reader)
    {
        if (singleSymbol >= 0)
        {
            return singleSymbol;
        }

        int code = 0;
        int first = 0;
        int index = 0;

        // The code is complete (FromLengths), so a symbol is found by length MaximumLength at the latest.
        for (int length = 1; ; length++)
        {
            code |= reader.ReadBit();
            int count = lengthCounts[length];
            if (code - count < first)
            {
                return symbolsByCode[index + (code - first)];
            }

            index += count;
            first = (first + count) << 1;
            code <<= 1;
        }
    }
}
