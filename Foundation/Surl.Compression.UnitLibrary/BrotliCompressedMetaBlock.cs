namespace Surl.Compression;

/// <summary>
/// What a compressed meta-block's header holds after its length (RFC 7932 section 9.2): the three
/// block categories, the distance parameters, the context modes and maps, and every prefix code its
/// commands use.
/// </summary>
/// <param name="Literals">The literal block types.</param>
/// <param name="Inserts">The insert-and-copy length block types.</param>
/// <param name="Distances">The distance block types.</param>
/// <param name="PostfixBits">NPOSTFIX.</param>
/// <param name="DirectCodes">NDIRECT, already shifted left by NPOSTFIX.</param>
/// <param name="ContextModes">The context mode of each literal block type.</param>
/// <param name="LiteralMap">The literal context map, 64 entries per literal block type.</param>
/// <param name="DistanceMap">The distance context map, 4 entries per distance block type.</param>
/// <param name="LiteralCodes">The literal prefix codes.</param>
/// <param name="InsertCodes">The insert-and-copy length prefix codes, one per block type.</param>
/// <param name="DistanceCodes">The distance prefix codes.</param>
internal sealed record BrotliCompressedMetaBlock(
    BrotliBlockCategory Literals,
    BrotliBlockCategory Inserts,
    BrotliBlockCategory Distances,
    int PostfixBits,
    int DirectCodes,
    int[] ContextModes,
    byte[] LiteralMap,
    byte[] DistanceMap,
    BrotliPrefixCode[] LiteralCodes,
    BrotliPrefixCode[] InsertCodes,
    BrotliPrefixCode[] DistanceCodes)
{
    private const int LiteralContextCount = 64;
    private const int DistanceContextCount = 4;
    private const int LiteralAlphabetSize = 256;

    /// <summary>Reads the header's fields that follow the meta-block length and the uncompressed flag.</summary>
    public static BrotliCompressedMetaBlock Read(BrotliBitReader reader)
    {
        BrotliBlockCategory literals = BrotliBlockCategory.Read(reader);
        BrotliBlockCategory inserts = BrotliBlockCategory.Read(reader);
        BrotliBlockCategory distances = BrotliBlockCategory.Read(reader);
        int postfixBits = reader.ReadBits(2);
        int directCodes = reader.ReadBits(4) << postfixBits;
        int[] contextModes = [.. Enumerable.Range(0, literals.TypeCount).Select(_ => reader.ReadBits(2))];
        (byte[] literalMap, int literalTreeCount) = ReadMap(reader, literals.TypeCount * LiteralContextCount);
        (byte[] distanceMap, int distanceTreeCount) = ReadMap(reader, distances.TypeCount * DistanceContextCount);
        return new BrotliCompressedMetaBlock(
            literals,
            inserts,
            distances,
            postfixBits,
            directCodes,
            contextModes,
            literalMap,
            distanceMap,
            ReadCodes(reader, literalTreeCount, LiteralAlphabetSize),
            ReadCodes(reader, inserts.TypeCount, BrotliLengthCodes.InsertAndCopySymbolCount),
            ReadCodes(reader, distanceTreeCount, 16 + directCodes + (48 << postfixBits)));
    }

    private static (byte[] Map, int TreeCount) ReadMap(BrotliBitReader reader, int size)
    {
        int treeCount = BrotliBlockCategory.ReadCount(reader);
        return (treeCount >= 2 ? BrotliContextMap.Read(reader, treeCount, size) : new byte[size], treeCount);
    }

    private static BrotliPrefixCode[] ReadCodes(BrotliBitReader reader, int count, int alphabetSize) =>
        [.. Enumerable.Range(0, count).Select(_ => BrotliPrefixCodeReader.Read(reader, alphabetSize))];
}
