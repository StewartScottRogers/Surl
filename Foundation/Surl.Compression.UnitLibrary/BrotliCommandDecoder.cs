namespace Surl.Compression;

/// <summary>
/// Decodes the commands of compressed meta-blocks (RFC 7932 sections 9.3 and 10) into one output that
/// is shared by every meta-block of the stream, with the last distances, and a raw LZ77 dictionary
/// that distances beyond the window may reach (RFC 9841 section 3.2).
/// </summary>
internal sealed class BrotliCommandDecoder(BoundedDecompressionOutput output, long windowSize, byte[] dictionary)
{
    private readonly BrotliDistanceRing distances = new();

    /// <summary>Decodes the commands of <paramref name="metaBlock"/> until they have written <paramref name="length"/> bytes.</summary>
    public void Decode(BrotliBitReader reader, BrotliCompressedMetaBlock metaBlock, int length)
    {
        int end = output.Count + length;
        while (output.Count < end)
        {
            int symbol = metaBlock.InsertCodes[metaBlock.Inserts.NextItemType(reader)].ReadSymbol(reader);
            (int insertLength, int copyLength) = BrotliLengthCodes.ReadInsertAndCopyLengths(reader, symbol);
            WriteLiterals(reader, metaBlock, insertLength, end);
            if (output.Count == end)
            {
                return;
            }

            (long distance, bool pushesDistance) = symbol < BrotliLengthCodes.FirstSymbolWithDistance
                ? (distances.Last, false)
                : ReadDistance(reader, metaBlock, copyLength);
            CopyOrLookUp(distance, copyLength, end, pushesDistance);
        }
    }

    private void WriteLiterals(BrotliBitReader reader, BrotliCompressedMetaBlock metaBlock, int count, int end)
    {
        if (count > end - output.Count)
        {
            throw DecompressionRefusedException.Malformed("an insert is longer than the meta-block's remaining length");
        }

        for (int written = 0; written < count; written++)
        {
            int type = metaBlock.Literals.NextItemType(reader);
            ReadOnlySpan<byte> history = output.Written;
            byte last = history.Length > 0 ? history[^1] : (byte)0;
            byte beforeLast = history.Length > 1 ? history[^2] : (byte)0;
            int context = BrotliContextLookup.ContextId(metaBlock.ContextModes[type], last, beforeLast);
            BrotliPrefixCode code = metaBlock.LiteralCodes[metaBlock.LiteralMap[(type * 64) + context]];
            output.Append([(byte)code.ReadSymbol(reader)]);
        }
    }

    private (long Distance, bool PushesDistance) ReadDistance(BrotliBitReader reader, BrotliCompressedMetaBlock metaBlock, int copyLength)
    {
        int type = metaBlock.Distances.NextItemType(reader);
        int context = Math.Min(copyLength - 2, 3);
        BrotliPrefixCode code = metaBlock.DistanceCodes[metaBlock.DistanceMap[(type * 4) + context]];
        int symbol = code.ReadSymbol(reader);
        return (distances.Resolve(symbol, reader, metaBlock.PostfixBits, metaBlock.DirectCodes), symbol != 0);
    }

    private void CopyOrLookUp(long distance, int copyLength, int end, bool pushesDistance)
    {
        long maximumDistance = Math.Min(windowSize, output.Count);
        if (distance > maximumDistance + dictionary.Length)
        {
            LookUpStaticWord(distance - (maximumDistance + 1 + dictionary.Length), copyLength, end);
            return;
        }

        if (copyLength > end - output.Count)
        {
            throw DecompressionRefusedException.Malformed("a copy is longer than the meta-block's remaining length");
        }

        if (pushesDistance)
        {
            distances.Push(distance);
        }

        if (distance <= maximumDistance)
        {
            output.CopyFromEarlier(distance, copyLength, 0);
            return;
        }

        CopyFromDictionary(dictionary.Length + maximumDistance - distance, copyLength);
    }

    /// <summary>Copies from the raw dictionary at <paramref name="address"/>, then, if it ends first, on from the output's first byte (RFC 9841 section 3.2).</summary>
    private void CopyFromDictionary(long address, int copyLength)
    {
        int fromDictionary = (int)Math.Min(copyLength, dictionary.Length - address);
        output.Append(dictionary.AsSpan((int)address, fromDictionary));
        if (fromDictionary < copyLength)
        {
            output.CopyFromEarlier(output.Count, copyLength - fromDictionary, 0);
        }
    }

    private void LookUpStaticWord(long wordId, int copyLength, int end)
    {
        if (copyLength is < BrotliStaticDictionary.MinimumWordLength or > BrotliStaticDictionary.MaximumWordLength)
        {
            throw DecompressionRefusedException.Malformed("a static dictionary reference has a length outside 4 to 24");
        }

        long transformId = wordId >> BrotliStaticDictionary.WordIndexBits(copyLength);
        if (transformId >= BrotliWordTransforms.Count)
        {
            throw DecompressionRefusedException.Malformed("a static dictionary reference names a transform beyond the 121");
        }

        int index = (int)(wordId & (BrotliStaticDictionary.WordCount(copyLength) - 1));
        byte[] word = BrotliWordTransforms.All[transformId].Apply(BrotliStaticDictionary.Word(copyLength, index));
        if (word.Length > end - output.Count)
        {
            throw DecompressionRefusedException.Malformed("a static dictionary word is longer than the meta-block's remaining length");
        }

        output.Append(word);
    }
}
