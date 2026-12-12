using static Surl.Compression.ZstdTestFrames;

namespace Surl.Compression;

/// <summary>
/// A raw-content dictionary, the prefix of RFC 8878, section 5: history before a frame's first byte, with
/// no <c>Dictionary_ID</c>. The decoder side is pinned with a frame written by hand whose only sequence
/// reaches into the prefix through the starting repeat offsets 1, 4 and 8 (section 3.1.1.5); the encoder
/// side by round trips, by the Window_Descriptor formula of section 3.1.1.1.2 and by the 8 MiB limit
/// ADR-0214 decision 4 sets.
/// </summary>
[TestClass]
public sealed class ZstdPrefixDictionaryTests
{
    private const int EightMebibytes = 8 * 1024 * 1024;

    private static byte[] Shared => CompressionTestInputs.Incompressible(600, 11);

    [TestMethod]
    public void Decode_FrameWhoseMatchReachesIntoThePrefix_DecodesWithItAndIsMalformedWithout()
    {
        // No literals, one sequence: Offset_Value 2 with literal length 0 is the third repeat offset,
        // 8, so the match copies 3 bytes from 8 back of an empty frame, which is the prefix's start.
        byte[] sequences = ZstdSequencesWriter.Section(
            [new(0, 2, 3)],
            0x54,
            [0, 1, 0],
            ZstdFiniteStateEntropyTable.Rle(0),
            ZstdFiniteStateEntropyTable.Rle(1),
            ZstdFiniteStateEntropyTable.Rle(0));
        byte[] frame = Frame(CompressedBlock(true, ZstdHuffmanLiteralsWriter.RawLiterals([]), sequences));

        DecompressionResult with = ZstdFrameDecoder.Decode(frame, 100, "abcdefgh"u8);
        DecompressionResult without = ZstdFrameDecoder.Decode(frame, 100);

        Assert.AreEqual(DecompressionOutcome.Decompressed, with.Outcome);
        CollectionAssert.AreEqual("abc"u8.ToArray(), with.Output);
        Assert.AreEqual(DecompressionOutcome.Malformed, without.Outcome);
    }

    [TestMethod]
    public void Decode_FrameWithNoMatchIntoThePrefix_DecodesAsBeforeWithOrWithoutIt()
    {
        byte[] frame = Frame(RawBlock(true, "hello"u8.ToArray()));

        DecompressionResult with = ZstdFrameDecoder.Decode(frame, 5, "abcdefgh"u8);

        Assert.AreEqual(DecompressionOutcome.Decompressed, with.Outcome);
        CollectionAssert.AreEqual("hello"u8.ToArray(), with.Output);
        CollectionAssert.AreEqual("hello"u8.ToArray(), ZstdFrameDecoder.Decode(frame, 5).Output);
    }

    [TestMethod]
    public void Decode_TwoFramesAndAPrefix_GivesEachFrameThePrefixButNotTheOtherFrame()
    {
        byte[] sequences = ZstdSequencesWriter.Section(
            [new(0, 2, 3)],
            0x54,
            [0, 1, 0],
            ZstdFiniteStateEntropyTable.Rle(0),
            ZstdFiniteStateEntropyTable.Rle(1),
            ZstdFiniteStateEntropyTable.Rle(0));
        byte[] reaching = Frame(CompressedBlock(true, ZstdHuffmanLiteralsWriter.RawLiterals([]), sequences));

        DecompressionResult result = ZstdFrameDecoder.Decode([.. reaching, .. Frame(RawBlock(true, "xy"u8.ToArray())), .. reaching], 8, "abcdefgh"u8);

        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome);
        CollectionAssert.AreEqual("abcxyabc"u8.ToArray(), result.Output);
    }

    [TestMethod]
    public void Decode_ThePrefixDoesNotCountAgainstTheOutputBound()
    {
        byte[] frame = Frame(RawBlock(true, "hello"u8.ToArray()));

        Assert.AreEqual(DecompressionOutcome.Decompressed, ZstdFrameDecoder.Decode(frame, 5, new byte[1000]).Outcome);
        Assert.AreEqual(DecompressionOutcome.OutputBoundPassed, ZstdFrameDecoder.Decode(frame, 4, new byte[1000]).Outcome);
        Assert.AreEqual(DecompressionOutcome.Decompressed, ZstdFrameDecoder.Decode(frame, int.MaxValue, "abcdefgh"u8).Outcome);
    }

    [TestMethod]
    public void Decode_FrameNamingADictionaryId_IsStillMalformedWithAPrefix()
    {
        byte[] frame = FrameWithHeader([0x01, 0x00, 0x07], RawBlock(true, []));

        Assert.AreEqual(DecompressionOutcome.Malformed, ZstdFrameDecoder.Decode(frame, 10, "abcdefgh"u8).Outcome);
    }

    [TestMethod]
    public void Encode_InputSharingTextWithThePrefix_RoundTripsWithItAndIsSmaller()
    {
        byte[] prefix = Shared;
        byte[] input = [.. Shared, .. "tail"u8];

        byte[] withPrefix = ZstdFrameEncoder.Encode(input, prefix);
        byte[] withoutPrefix = ZstdFrameEncoder.Encode(input);

        Assert.IsLessThan(withoutPrefix.Length, withPrefix.Length);
        DecompressionResult result = ZstdFrameDecoder.Decode(withPrefix, input.Length, prefix);
        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome);
        CollectionAssert.AreEqual(input, result.Output);
    }

    [TestMethod]
    public void Encode_FrameWrittenWithAPrefix_IsMalformedWithoutIt()
    {
        byte[] encoded = ZstdFrameEncoder.Encode(Shared, Shared);

        Assert.AreEqual(DecompressionOutcome.Malformed, ZstdFrameDecoder.Decode(encoded, int.MaxValue).Outcome);
    }

    [TestMethod]
    public void Encode_PrefixAndEmptyInput_RoundTripsToNothing()
    {
        byte[] encoded = ZstdFrameEncoder.Encode([], Shared);

        DecompressionResult result = ZstdFrameDecoder.Decode(encoded, 0, Shared);

        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome);
        Assert.IsEmpty(result.Output);
    }

    [TestMethod]
    public void Encode_InputPastOneBlockAndAPrefix_RoundTrips()
    {
        byte[] prefix = CompressionTestInputs.Repetitive(3000);
        byte[] input = CompressionTestInputs.Repetitive(ZstdFrameEncoder.BlockInputLength + 5000);

        byte[] encoded = ZstdFrameEncoder.Encode(input, prefix);

        CollectionAssert.AreEqual(input, ZstdFrameDecoder.Decode(encoded, input.Length, prefix).Output);
    }

    [TestMethod]
    public void Encode_EmptyPrefix_GivesTheBytesEncodeWithoutOneGives()
    {
        byte[] input = CompressionTestInputs.Repetitive(5000);

        CollectionAssert.AreEqual(ZstdFrameEncoder.Encode(input), ZstdFrameEncoder.Encode(input, []));
    }

    [TestMethod]
    public void Encode_SameInputAndPrefix_GivesTheSameBytesEveryTime()
    {
        byte[] input = [.. Shared, .. "tail"u8];

        CollectionAssert.AreEqual(ZstdFrameEncoder.Encode(input, Shared), ZstdFrameEncoder.Encode(input, Shared));
    }

    [TestMethod]
    public void Encode_WithAPrefix_WritesAFrameWithAWindowDescriptorAndAFourByteContentSize()
    {
        byte[] encoded = ZstdFrameEncoder.Encode("abcdabcdabcdabcd"u8, "abcd"u8);

        // The magic, the descriptor 0x80 (Frame_Content_Size_flag 2, not single-segment, no checksum or
        // dictionary), the Window_Descriptor 0 (1 KiB, which holds the 20 bytes), the content size 16.
        CollectionAssert.AreEqual(new byte[] { 0x28, 0xB5, 0x2F, 0xFD, 0x80, 0x00, 0x10, 0x00, 0x00, 0x00 }, encoded[..10]);
    }

    [TestMethod]
    [DataRow(1000, 0, 1024)]
    [DataRow(1024, 0, 1024)]
    [DataRow(1025, 1, 1152)]
    [DataRow(2047, 8, 2048)]
    [DataRow(2048, 8, 2048)]
    [DataRow(2049, 9, 2304)]
    [DataRow(100000, 0, 0)]
    [DataRow(EightMebibytes, 0x68, EightMebibytes)]
    [DataRow(EightMebibytes - 1, 0x68, EightMebibytes)]
    public void Encode_WithAPrefix_NamesTheSmallestWindowThatHoldsPrefixAndInput(int total, int expectedByte, int expectedWindow)
    {
        int prefixLength = total / 2;
        byte[] prefix = new byte[prefixLength];
        byte[] input = CompressionTestInputs.Incompressible(total - prefixLength, 5);

        byte[] encoded = ZstdFrameEncoder.Encode(input, prefix);

        int window = WindowSizeOf(encoded[5]);
        Assert.IsGreaterThanOrEqualTo(total, window);
        Assert.IsLessThanOrEqualTo(EightMebibytes, window);
        Assert.AreEqual(0x80, encoded[4]);
        if (expectedWindow != 0)
        {
            Assert.AreEqual(expectedByte, encoded[5]);
            Assert.AreEqual(expectedWindow, window);
        }
        else
        {
            Assert.IsLessThan(total, SmallerWindowThan(encoded[5]));
        }

        Assert.AreEqual(DecompressionOutcome.Decompressed, ZstdFrameDecoder.Decode(encoded, input.Length, prefix).Outcome);
    }

    [TestMethod]
    public void Encode_PrefixAndInputPastEightMebibytes_IsRefused()
    {
        byte[] prefix = new byte[EightMebibytes];

        Assert.ThrowsExactly<ArgumentException>(() => ZstdFrameEncoder.Encode([0x41], prefix));
        Assert.ThrowsExactly<ArgumentException>(() => ZstdFrameEncoder.Encode(new byte[EightMebibytes + 1]));
    }

    /// <summary>RFC 8878, section 3.1.1.1.2: windowBase 2^(10 + Exponent), plus windowBase / 8 times Mantissa.</summary>
    private static int WindowSizeOf(byte descriptor)
    {
        int windowBase = 1 << (10 + (descriptor >> 3));
        return windowBase + (windowBase / 8 * (descriptor & 7));
    }

    /// <summary>The window one Mantissa step under <paramref name="descriptor"/>'s, or 0 for the smallest.</summary>
    private static int SmallerWindowThan(byte descriptor) => descriptor == 0 ? 0 : WindowSizeOf((byte)(descriptor - 1));
}
