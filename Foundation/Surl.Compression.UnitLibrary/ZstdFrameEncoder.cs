using System.Buffers.Binary;
using System.Numerics;

namespace Surl.Compression;

/// <summary>
/// Encodes one zstd frame (RFC 8878) as ADR-0105 decision 4 specifies: a single-segment frame header
/// with <c>Frame_Content_Size</c> in the fewest bytes that hold it, no dictionary (unless a raw prefix is given, see <see cref="Encode"/>) and no content
/// checksum, then the input in blocks of at most 128 KiB. A block of one byte repeated is an RLE
/// block; otherwise it is a Compressed block - Raw literals and a sequences section in
/// Predefined_Mode from a greedy matcher with repeat offsets - when that is smaller than the block,
/// and a Raw block when it is not. Empty input is one empty Raw block.
/// </summary>
public static class ZstdFrameEncoder
{
    /// <summary>How much input each block holds: Block_Maximum_Size, 128 KiB.</summary>
    public const int BlockInputLength = ZstdFrameDecoder.MaximumBlockSize;

    /// <summary>The largest window a frame with a prefix names, and so the most prefix plus input together: 8 MiB.</summary>
    public const int MaximumWindowSize = 8 * 1024 * 1024;

    private const int MinimumWindowSize = 1024;
    private const int FourByteContentSizeFlag = 2;
    private const byte SingleSegmentFlag = 0x20;
    private const int RawBlock = 0;
    private const int RleBlock = 1;
    private const int CompressedBlock = 2;
    private const int OneByteContentSizeLimit = 256;
    private const int TwoByteContentSizeLimit = 65536 + 256;
    private const int OneByteLiteralsSizeLimit = 32;
    private const int TwoByteLiteralsSizeLimit = 4096;
    private const int TwoByteLiteralsSizeFormat = 0b0100;
    private const int ThreeByteLiteralsSizeFormat = 0b1100;

    /// <summary>
    /// The zstd frame holding <paramref name="input"/>. A non-empty <paramref name="prefix"/> is a raw-content
    /// dictionary (RFC 8878, section 5): history the matcher may reach into, with no <c>Dictionary_ID</c>,
    /// so the frame decodes only with it. Such a frame is not single-segment: its Window_Descriptor names
    /// the smallest window that holds prefix and input together, at most <see cref="MaximumWindowSize"/>.
    /// With no prefix the frame is the one <c>Encode(input)</c> writes.
    /// </summary>
    /// <exception cref="ArgumentException">The prefix and the input together pass <see cref="MaximumWindowSize"/>.</exception>
    public static byte[] Encode(ReadOnlySpan<byte> input, ReadOnlySpan<byte> prefix = default)
    {
        if ((long)prefix.Length + input.Length > MaximumWindowSize)
        {
            throw new ArgumentException("the prefix and the input together pass the largest window, 8 MiB");
        }

        byte[] data = [.. prefix, .. input];
        List<byte> frame = [];
        AppendLittleEndian(frame, ZstdFrameDecoder.MagicNumber, sizeof(uint));
        AppendHeader(frame, input.Length, prefix.Length == 0 ? 0 : data.Length);
        ZstdSequenceFinder finder = new(data);
        finder.Remember(prefix.Length);
        int start = prefix.Length;
        do
        {
            int end = Math.Min(start + BlockInputLength, data.Length);
            AppendBlock(frame, data, finder, start, end);
            start = end;
        }
        while (start < data.Length);

        return [.. frame];
    }

    /// <summary>
    /// The frame header after the magic (RFC 8878, section 3.1.1.1). With no window (<paramref name="windowSize"/>
    /// 0): a descriptor marking the frame single-segment, so that no window descriptor follows, and
    /// <c>Frame_Content_Size</c> in 1, 2 (counting from 256) or 4 bytes. Otherwise: a descriptor with a
    /// 4-byte <c>Frame_Content_Size</c>, then the Window_Descriptor for <paramref name="windowSize"/>.
    /// </summary>
    private static void AppendHeader(List<byte> frame, int contentSize, int windowSize)
    {
        if (windowSize != 0)
        {
            frame.Add(FourByteContentSizeFlag << 6);
            frame.Add(WindowDescriptor(windowSize));
            AppendLittleEndian(frame, (uint)contentSize, sizeof(uint));
            return;
        }

        (int flag, int length, int value) = contentSize switch
        {
            < OneByteContentSizeLimit => (0, 1, contentSize),
            < TwoByteContentSizeLimit => (1, 2, contentSize - OneByteContentSizeLimit),
            _ => (FourByteContentSizeFlag, 4, contentSize),
        };
        frame.Add((byte)((flag << 6) | SingleSegmentFlag));
        AppendLittleEndian(frame, (uint)value, length);
    }

    /// <summary>
    /// The Window_Descriptor byte (RFC 8878, section 3.1.1.1.2) of the smallest window of at least
    /// <paramref name="windowSize"/> bytes: Exponent in the top 5 bits and Mantissa in the low 3, the window
    /// being 2^(10+Exponent) plus Mantissa eighths of that. A Mantissa that rounds up to 8 carries into the Exponent.
    /// </summary>
    private static byte WindowDescriptor(int windowSize)
    {
        if (windowSize <= MinimumWindowSize)
        {
            return 0;
        }

        int exponent = BitOperations.Log2((uint)(windowSize - 1)) - 10;
        int eighth = MinimumWindowSize << exponent >> 3;
        int mantissa = ((windowSize - (MinimumWindowSize << exponent)) + eighth - 1) / eighth;
        return (byte)((exponent << 3) + mantissa);
    }
    /// <summary>Appends the block for <c>data[start..end]</c>, marked last when it reaches the end of the data.</summary>
    private static void AppendBlock(List<byte> frame, byte[] data, ZstdSequenceFinder finder, int start, int end)
    {
        bool last = end == data.Length;
        ReadOnlySpan<byte> block = data.AsSpan(start, end - start);
        if (block.Length > 1 && !block[1..].ContainsAnyExcept(block[0]))
        {
            AppendBlockHeader(frame, last, RleBlock, block.Length);
            frame.Add(block[0]);
            return;
        }

        ZstdBlockSequences found = finder.Find(start, end);
        byte[] compressed = [.. LiteralsHeader(found.Literals.Length), .. found.Literals, .. ZstdSequencesEncoder.Encode(found.Sequences)];
        if (compressed.Length < block.Length)
        {
            finder.Keep(found);
            AppendBlockHeader(frame, last, CompressedBlock, compressed.Length);
            frame.AddRange(compressed);
            return;
        }

        AppendBlockHeader(frame, last, RawBlock, block.Length);
        frame.AddRange(block);
    }

    /// <summary>
    /// A Raw literals section header (RFC 8878, section 3.1.1.3.1.1): block type 0, then the size in
    /// 5 bits of one byte, 12 bits of two (size format 01) or 20 bits of three (size format 11).
    /// </summary>
    private static byte[] LiteralsHeader(int size) => size switch
    {
        < OneByteLiteralsSizeLimit => [(byte)(size << 3)],
        < TwoByteLiteralsSizeLimit => [(byte)((size << 4) | TwoByteLiteralsSizeFormat), (byte)(size >> 4)],
        _ => [(byte)((size << 4) | ThreeByteLiteralsSizeFormat), (byte)(size >> 4), (byte)(size >> 12)],
    };

    /// <summary>The 3-byte block header (RFC 8878, section 3.1.1.2): Last_Block, Block_Type and Block_Size.</summary>
    private static void AppendBlockHeader(List<byte> frame, bool last, int type, int size) =>
        AppendLittleEndian(frame, (uint)((size << 3) | (type << 1) | (last ? 1 : 0)), 3);

    private static void AppendLittleEndian(List<byte> output, uint value, int length)
    {
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        output.AddRange(bytes[..length]);
    }
}
