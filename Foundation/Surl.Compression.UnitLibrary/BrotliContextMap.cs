namespace Surl.Compression;

/// <summary>Reads a context map (RFC 7932 section 7.3): which prefix code each block type and context ID uses.</summary>
internal static class BrotliContextMap
{
    /// <summary>
    /// Reads a map of <paramref name="size"/> entries over <paramref name="treeCount"/> prefix codes
    /// (<paramref name="treeCount"/> is at least 2), undoing its run-length coding of zeros and, when the
    /// stream asks, its move-to-front transform.
    /// </summary>
    public static byte[] Read(BrotliBitReader reader, int treeCount, int size)
    {
        int runLengthMax = reader.ReadBit() == 0 ? 0 : reader.ReadBits(4) + 1;
        BrotliPrefixCode code = BrotliPrefixCodeReader.Read(reader, treeCount + runLengthMax);
        byte[] map = new byte[size];
        int index = 0;
        while (index < size)
        {
            index += ReadEntries(reader, code, runLengthMax, map, index);
        }

        if (reader.ReadBit() == 1)
        {
            UndoMoveToFront(map);
        }

        return map;
    }

    /// <summary>Reads one symbol into <paramref name="map"/> at <paramref name="index"/> and returns how many entries it filled: 1, or a run of zeros.</summary>
    private static int ReadEntries(BrotliBitReader reader, BrotliPrefixCode code, int runLengthMax, byte[] map, int index)
    {
        int symbol = code.ReadSymbol(reader);
        if (symbol == 0 || symbol > runLengthMax)
        {
            map[index] = (byte)(symbol == 0 ? 0 : symbol - runLengthMax);
            return 1;
        }

        int run = (1 << symbol) + reader.ReadBits(symbol);
        if (run > map.Length - index)
        {
            throw DecompressionRefusedException.Malformed("a context map's run of zeros runs past its end");
        }

        return run;
    }

    private static void UndoMoveToFront(byte[] values)
    {
        byte[] recent = [.. Enumerable.Range(0, 256).Select(value => (byte)value)];
        for (int index = 0; index < values.Length; index++)
        {
            int position = values[index];
            byte value = recent[position];
            values[index] = value;
            Array.Copy(recent, 0, recent, 1, position);
            recent[0] = value;
        }
    }
}
