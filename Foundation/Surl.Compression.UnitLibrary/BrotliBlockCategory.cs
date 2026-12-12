namespace Surl.Compression;

/// <summary>
/// The block types of one block category of a meta-block (literals, insert-and-copy lengths or
/// distances; RFC 7932 section 6): which type is current and how many items it still covers.
/// </summary>
internal sealed class BrotliBlockCategory
{
    private readonly BrotliPrefixCode? typeCode;
    private readonly BrotliPrefixCode? countCode;
    private int previousType = 1;
    private int remaining;

    private BrotliBlockCategory(int typeCount, BrotliPrefixCode? typeCode, BrotliPrefixCode? countCode, int firstCount)
    {
        TypeCount = typeCount;
        this.typeCode = typeCode;
        this.countCode = countCode;
        remaining = firstCount;
    }

    /// <summary>How many block types the category has (NBLTYPES).</summary>
    public int TypeCount { get; }

    /// <summary>The current block type, 0 at first.</summary>
    public int Type { get; private set; }

    /// <summary>
    /// Reads a count written in the variable-length form NBLTYPES and NTREES use (section 9.2): 1, 2, or
    /// 3 to 256 with extra bits.
    /// </summary>
    public static int ReadCount(BrotliBitReader reader)
    {
        if (reader.ReadBit() == 0)
        {
            return 1;
        }

        int extraBits = reader.ReadBits(3);
        return (1 << extraBits) + 1 + reader.ReadBits(extraBits);
    }

    /// <summary>Reads a category from the meta-block header: its type count and, with two or more types, its two codes and first count.</summary>
    public static BrotliBlockCategory Read(BrotliBitReader reader)
    {
        int typeCount = ReadCount(reader);
        if (typeCount == 1)
        {
            return new BrotliBlockCategory(1, null, null, int.MaxValue);
        }

        BrotliPrefixCode typeCode = BrotliPrefixCodeReader.Read(reader, typeCount + 2);
        BrotliPrefixCode countCode = BrotliPrefixCodeReader.Read(reader, BrotliLengthCodes.BlockCountSymbolCount);
        return new BrotliBlockCategory(typeCount, typeCode, countCode, BrotliLengthCodes.ReadBlockCount(reader, countCode));
    }

    /// <summary>Counts one item of the category against the current block, first switching to the next block when the current one is used up; returns the block type that item has.</summary>
    public int NextItemType(BrotliBitReader reader)
    {
        if (remaining == 0)
        {
            SwitchBlock(reader);
        }

        remaining--;
        return Type;
    }

    private void SwitchBlock(BrotliBitReader reader)
    {
        int symbol = typeCode!.ReadSymbol(reader);
        int next = symbol switch
        {
            0 => previousType,
            1 => (Type + 1) % TypeCount,
            _ => symbol - 2,
        };

        previousType = Type;
        Type = next;
        remaining = BrotliLengthCodes.ReadBlockCount(reader, countCode!);
    }
}
