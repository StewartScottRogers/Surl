using System.Buffers.Binary;

namespace Surl.Compression;

/// <summary>One Brotli command: <see cref="InsertLength"/> literals, then a copy of <see cref="CopyLength"/> bytes from <see cref="Distance"/> back (a copy of 0 ends the stream).</summary>
internal readonly record struct BrotliCommand(int InsertLength, int CopyLength, int Distance);

/// <summary>
/// Plans the commands for an input that follows a raw dictionary: a greedy hash-table matcher over the dictionary
/// and the input joined, which takes the last earlier position whose four bytes agree. A copy from the dictionary
/// stops at the dictionary's end, and a distance is simply how far back the source lies in the joined bytes, which
/// is what RFC 9841 section 3.2 makes it when the window holds the whole input.
/// </summary>
internal static class BrotliMatchPlanner
{
    /// <summary>The shortest copy planned.</summary>
    public const int MinimumMatchLength = 4;

    private const int HashBits = 16;

    /// <summary>The commands that rebuild <c>joined[dictionaryLength..]</c>, the last one insert-only when literals trail.</summary>
    public static List<BrotliCommand> Plan(byte[] joined, int dictionaryLength)
    {
        int[] lastPositionPlusOne = new int[1 << HashBits];
        for (int position = 0; position + MinimumMatchLength <= dictionaryLength; position++)
        {
            Remember(joined, lastPositionPlusOne, position);
        }

        List<BrotliCommand> commands = [];
        int cursor = dictionaryLength;
        int insertStart = cursor;
        while (cursor + MinimumMatchLength <= joined.Length)
        {
            int source = Remember(joined, lastPositionPlusOne, cursor);
            int length = source < 0 ? 0 : MatchLength(joined, source, cursor, dictionaryLength);
            if (length < MinimumMatchLength)
            {
                cursor++;
                continue;
            }

            commands.Add(new BrotliCommand(cursor - insertStart, length, cursor - source));
            int matchEnd = cursor + length;
            for (cursor++; cursor < matchEnd && cursor + MinimumMatchLength <= joined.Length; cursor++)
            {
                Remember(joined, lastPositionPlusOne, cursor);
            }

            cursor = matchEnd;
            insertStart = cursor;
        }

        if (insertStart < joined.Length)
        {
            commands.Add(new BrotliCommand(joined.Length - insertStart, 0, 0));
        }

        return commands;
    }

    /// <summary>Notes <paramref name="position"/> and returns the position noted before for the same hash, or -1.</summary>
    private static int Remember(byte[] joined, int[] lastPositionPlusOne, int position)
    {
        uint key = BinaryPrimitives.ReadUInt32LittleEndian(joined.AsSpan(position));
        int slot = (int)((key * 2654435761U) >> (32 - HashBits));
        int previous = lastPositionPlusOne[slot] - 1;
        lastPositionPlusOne[slot] = position + 1;
        return previous;
    }

    private static int MatchLength(byte[] joined, int source, int cursor, int dictionaryLength)
    {
        int limit = source < dictionaryLength ? Math.Min(dictionaryLength - source, joined.Length - cursor) : joined.Length - cursor;
        int length = 0;
        while (length < limit && joined[source + length] == joined[cursor + length])
        {
            length++;
        }

        return length;
    }
}
