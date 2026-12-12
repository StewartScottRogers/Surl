namespace Surl.Compression;

/// <summary>
/// Brotli's built-in dictionary of common words (RFC 7932 section 8 and appendix A): 122,784 bytes
/// read from an embedded copy of the RFC's own hexadecimal text, words of 4 to 24 bytes grouped by
/// length, each reached through any of the 121 word transformations.
/// </summary>
internal static class BrotliStaticDictionary
{
    /// <summary>The shortest word a dictionary reference may copy.</summary>
    public const int MinimumWordLength = 4;

    /// <summary>The longest word a dictionary reference may copy.</summary>
    public const int MaximumWordLength = 24;

    /// <summary>The size of the dictionary's data, <c>DICTSIZE</c> in the RFC.</summary>
    public const int Size = 122784;

    /// <summary>The base-2 logarithm of how many words each length has (<c>NDBITS</c>), by length; none below 4.</summary>
    private static readonly int[] WordCountBits =
        [0, 0, 0, 0, 10, 10, 11, 11, 10, 10, 10, 10, 10, 9, 9, 8, 7, 7, 8, 7, 7, 6, 6, 5, 5];

    private static readonly byte[] Data = LoadData();

    private static readonly int[] Offsets = ComputeOffsets();

    /// <summary>How many words have <paramref name="length"/> bytes: <c>1 &lt;&lt; NDBITS</c>.</summary>
    public static int WordCount(int length) => 1 << WordCountBits[length];

    /// <summary>The number of bits of a reference's word ID that pick the word of <paramref name="length"/> bytes, the rest picking the transform.</summary>
    public static int WordIndexBits(int length) => WordCountBits[length];

    /// <summary>The base word of <paramref name="length"/> bytes at <paramref name="index"/> among those of its length.</summary>
    public static ReadOnlySpan<byte> Word(int length, int index) => Data.AsSpan(Offsets[length] + (index * length), length);

    /// <summary>All the dictionary's bytes.</summary>
    public static ReadOnlySpan<byte> Bytes => Data;

    private static byte[] LoadData()
    {
        using Stream stream = typeof(BrotliStaticDictionary).Assembly.GetManifestResourceStream("Surl.Compression.BrotliStaticDictionary.bin")!;
        byte[] data = new byte[Size];
        stream.ReadExactly(data);
        return data;
    }

    private static int[] ComputeOffsets()
    {
        int[] offsets = new int[MaximumWordLength + 1];
        for (int length = MinimumWordLength; length < MaximumWordLength; length++)
        {
            offsets[length + 1] = offsets[length] + (length * WordCount(length));
        }

        return offsets;
    }
}
