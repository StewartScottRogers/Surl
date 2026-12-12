namespace Surl.Compression;

/// <summary>
/// The four last distances a Brotli stream has used and the way a distance symbol is turned into a
/// distance (RFC 7932 section 4): the first 16 symbols name or adjust a past distance, the next
/// <c>NDIRECT</c> are the distances 1 and up, and the rest carry extra bits.
/// </summary>
internal sealed class BrotliDistanceRing
{
    private const int SpecialSymbolCount = 16;

    /// <summary>What symbols 4 to 9 add to the last distance, and 10 to 15 to the second-to-last.</summary>
    private static readonly int[] SpecialDeltas = [-1, 1, -2, 2, -3, 3];

    /// <summary>The last distances, the newest first; the stream starts with 4, 11, 15 and 16.</summary>
    private readonly long[] recent = [4, 11, 15, 16];

    /// <summary>
    /// The distance symbol and extra bits that name <paramref name="distance"/> (1 or more) outright, with NPOSTFIX 0 and
    /// NDIRECT 0: the inverse of <see cref="Resolve"/> for symbols from 16 up.
    /// </summary>
    public static (int Symbol, int ExtraBits, int ExtraValue) EncodeExplicit(long distance)
    {
        long shifted = distance + 3;
        int extraBits = System.Numerics.BitOperations.Log2((ulong)shifted) - 1;
        int high = (int)((shifted >> extraBits) & 1);
        return (SpecialSymbolCount + (2 * (extraBits - 1)) + high, extraBits, (int)(shifted & ((1L << extraBits) - 1)));
    }

    /// <summary>The newest distance in the ring.</summary>
    public long Last => recent[0];

    /// <summary>Adds <paramref name="distance"/> as the newest, forgetting the oldest.</summary>
    public void Push(long distance)
    {
        Array.Copy(recent, 0, recent, 1, recent.Length - 1);
        recent[0] = distance;
    }

    /// <summary>
    /// The distance <paramref name="symbol"/> stands for, reading its extra bits; the ring is not changed.
    /// Refuses as malformed a special symbol that comes to 0 or less.
    /// </summary>
    public long Resolve(int symbol, BrotliBitReader reader, int postfixBits, int directCodes)
    {
        if (symbol < SpecialSymbolCount)
        {
            return ResolveSpecial(symbol);
        }

        int coded = symbol - SpecialSymbolCount;
        if (coded < directCodes)
        {
            return coded + 1;
        }

        coded -= directCodes;
        int extraBitCount = 1 + (coded >> (postfixBits + 1));
        long extra = reader.ReadBits(extraBitCount);
        int high = coded >> postfixBits;
        int low = coded & ((1 << postfixBits) - 1);
        long offset = ((long)(2 + (high & 1)) << extraBitCount) - 4;
        return ((offset + extra) << postfixBits) + low + directCodes + 1;
    }

    private long ResolveSpecial(int symbol)
    {
        if (symbol < 4)
        {
            return recent[symbol];
        }

        long distance = recent[symbol < 10 ? 0 : 1] + SpecialDeltas[(symbol - 4) % 6];
        if (distance <= 0)
        {
            throw DecompressionRefusedException.Malformed("a distance symbol adjusts a past distance to 0 or less");
        }

        return distance;
    }
}
