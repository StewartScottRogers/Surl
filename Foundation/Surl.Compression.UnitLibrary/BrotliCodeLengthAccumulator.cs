namespace Surl.Compression;

/// <summary>
/// Collects the code lengths of a complex prefix code's symbols from the code length symbols read
/// (RFC 7932 section 3.5): 0 to 15 are lengths, 16 repeats the last non-zero length and 17 repeats
/// zero, and a repeat that directly follows a repeat of the same kind grows the earlier one's count.
/// It tracks how much of the code's 15-bit space the lengths have used.
/// </summary>
internal sealed class BrotliCodeLengthAccumulator(int alphabetSize)
{
    private const int RepeatPreviousLength = 16;
    private const int DefaultRepeatedLength = 8;

    private readonly int[] lengths = new int[alphabetSize];
    private int symbol;
    private int previousLength = DefaultRepeatedLength;
    private int repeatedLength;
    private int repeatCount;

    /// <summary>Whether more lengths are wanted: the alphabet is not full and the code's space not used up.</summary>
    public bool WantsMore => symbol < alphabetSize && SpaceLeft > 0;

    /// <summary>The 15-bit code space the lengths so far leave unused; negative when they overfill it.</summary>
    public int SpaceLeft { get; private set; } = 1 << BrotliPrefixCode.MaximumLength;

    /// <summary>The lengths collected, one per symbol, 0 for those not yet given.</summary>
    public int[] Lengths => lengths;

    /// <summary>Takes one code length symbol, reading a repeat's extra bits from <paramref name="reader"/>.</summary>
    public void Take(int codeLengthSymbol, BrotliBitReader reader)
    {
        if (codeLengthSymbol < RepeatPreviousLength)
        {
            repeatCount = 0;
            previousLength = codeLengthSymbol == 0 ? previousLength : codeLengthSymbol;
            Fill(codeLengthSymbol, 1);
        }
        else
        {
            TakeRepeat(codeLengthSymbol == RepeatPreviousLength, reader);
        }
    }

    private void TakeRepeat(bool repeatsPreviousLength, BrotliBitReader reader)
    {
        int newLength = repeatsPreviousLength ? previousLength : 0;
        int extraBits = repeatsPreviousLength ? 2 : 3;
        int earlierCount = newLength == repeatedLength ? repeatCount : 0;
        repeatedLength = newLength;
        repeatCount = (earlierCount == 0 ? 0 : (earlierCount - 2) << extraBits) + reader.ReadBits(extraBits) + 3;
        Fill(newLength, repeatCount - earlierCount);
    }

    private void Fill(int length, int count)
    {
        if (symbol + count > alphabetSize)
        {
            throw DecompressionRefusedException.Malformed("a repeated code length runs past the alphabet");
        }

        Array.Fill(lengths, length, symbol, count);
        symbol += count;
        SpaceLeft -= length == 0 ? 0 : count * ((1 << BrotliPrefixCode.MaximumLength) >> length);
    }
}
