using System.IO.Compression;
using System.Text;

namespace Surl.Compression;

[TestClass]
public sealed class BrotliCompoundDictionaryEncoderTests
{
    private const int Bound = 40 * 1024 * 1024;

    private static readonly byte[] Dictionary = Encoding.ASCII.GetBytes(
        "<html><head><title>Surl</title></head><body><div class=\"main\">Hello, World. This is the shared page; "
        + "the quick brown fox jumps over the lazy dog, and the end of the story is near.</div></body></html>\n");

    [TestMethod]
    public void Encode_InputSharingTextWithTheDictionary_DecodesToTheInput()
    {
        byte[] input = Encoding.ASCII.GetBytes("<html><head><title>Surl</title></head><body><div class=\"main\">Hello, Moon. This is the shared page; and more.</div></body></html>\n");

        AssertRoundTrip(input, Dictionary);
    }

    [TestMethod]
    public void Encode_InputSharingTextWithTheDictionary_IsSmallerThanTheBclEncoderWritesIt()
    {
        byte[] input = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(Dictionary).Replace("Hello", "Howdy", StringComparison.Ordinal));

        byte[] withDictionary = BrotliCompoundDictionaryEncoder.Encode(input, Dictionary);

        Assert.IsLessThan(BclEncode(input).Length, withDictionary.Length);
        AssertRoundTrip(input, Dictionary);
    }

    [TestMethod]
    public void Encode_InputThatIsTheWholeDictionary_IsASingleCopy()
    {
        byte[] stream = BrotliCompoundDictionaryEncoder.Encode(Dictionary, Dictionary);

        Assert.IsLessThan(40, stream.Length);
        AssertRoundTrip(Dictionary, Dictionary);
    }

    [TestMethod]
    public void Encode_NoDictionary_IsPlainBrotliTheBclDecoderReads()
    {
        foreach (byte[] input in Inputs())
        {
            byte[] stream = BrotliCompoundDictionaryEncoder.Encode(input);

            CollectionAssert.AreEqual(input, BclDecode(stream));
            AssertRoundTrip(input, []);
        }
    }

    [TestMethod]
    public void Encode_DictionaryThatTheInputDoesNotUse_StillDecodesToTheInput()
    {
        foreach (byte[] input in Inputs())
        {
            AssertRoundTrip(input, Dictionary);
            AssertRoundTrip(input, CompressionTestInputs.Incompressible(3000, 99));
        }
    }

    [TestMethod]
    public void Encode_InputOfEveryMeta_BlockLengthForm_DecodesToTheInput()
    {
        AssertRoundTrip(CompressionTestInputs.Repetitive(70_000), Dictionary);
        AssertRoundTrip(CompressionTestInputs.Repetitive(1_100_000), Dictionary);
    }

    [TestMethod]
    [DataRow(100, 10)]
    [DataRow(1000, 10)]
    [DataRow(1100, 11)]
    [DataRow(30_000, 15)]
    [DataRow(33_000, 16)]
    [DataRow(70_000, 17)]
    [DataRow(200_000, 18)]
    [DataRow(900_000, 20)]
    [DataRow(5_000_000, 23)]
    public void Encode_ChoosesTheSmallestWindowHoldingDictionaryAndInput(int length, int expectedWindowBits)
    {
        byte[] input = CompressionTestInputs.Repetitive(length);

        byte[] stream = BrotliCompoundDictionaryEncoder.Encode(input);

        Assert.AreEqual(expectedWindowBits, WindowBitsOf(stream) is { } bits ? bits : -1);
        CollectionAssert.AreEqual(input, BclDecode(stream));
    }

    [TestMethod]
    public void Encode_TheLargestAllowedSum_UsesA24BitWindowAndDecodes()
    {
        byte[] input = new byte[BrotliCompoundDictionaryEncoder.MaximumInputAndDictionaryLength - Dictionary.Length];
        input.AsSpan(0, 5000).Fill(7);

        byte[] stream = BrotliCompoundDictionaryEncoder.Encode(input, Dictionary);

        Assert.AreEqual(24, WindowBitsOf(stream));
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound, Dictionary);
        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome, result.Reason);
        Assert.IsTrue(input.AsSpan().SequenceEqual(result.Output));
    }

    [TestMethod]
    public void Encode_SumLongerThanTheWindow_IsRefused()
    {
        byte[] input = new byte[BrotliCompoundDictionaryEncoder.MaximumInputAndDictionaryLength - Dictionary.Length + 1];

        Assert.Throws<ArgumentException>(() => BrotliCompoundDictionaryEncoder.Encode(input, Dictionary));
    }

    [TestMethod]
    public void Encode_RunTwice_GivesTheSameBytes()
    {
        byte[] input = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(Dictionary) + "and a tail that is new, with some numbers 1234567890");

        CollectionAssert.AreEqual(BrotliCompoundDictionaryEncoder.Encode(input, Dictionary), BrotliCompoundDictionaryEncoder.Encode(input, Dictionary));
    }

    [TestMethod]
    public void Encode_EmptyInput_IsAnEmptyStream()
    {
        byte[] stream = BrotliCompoundDictionaryEncoder.Encode([], Dictionary);

        Assert.HasCount(2, stream);
        AssertRoundTrip([], Dictionary);
        CollectionAssert.AreEqual(Array.Empty<byte>(), BclDecode(BrotliCompoundDictionaryEncoder.Encode([])));
    }

    [TestMethod]
    public void Encode_InputWithAllByteValuesAndSkewedCounts_UsesLongPrefixCodesThatStillDecode()
    {
        // Counts like Fibonacci numbers force a Huffman tree deeper than 15, so the lengths are limited.
        List<byte> input = [];
        long previous = 1;
        long current = 1;
        for (int symbol = 0; symbol < 25; symbol++)
        {
            input.AddRange(Enumerable.Repeat((byte)(symbol * 7), (int)Math.Min(current, 40_000)));
            (previous, current) = (current, previous + current);
        }

        AssertRoundTrip([.. input], []);
    }

    [TestMethod]
    public void Encode_InputOfOneByteValue_UsesALoneLiteralCode()
    {
        AssertRoundTrip([5, 5, 5], []);
        AssertRoundTrip([1], Dictionary);
    }

    [TestMethod]
    public void Encode_LongLiteralRunsAndLongCopies_UseTheLargestLengthCodes()
    {
        byte[] noise = CompressionTestInputs.Incompressible(30_000, 5);
        byte[] input = [.. noise, .. noise];

        AssertRoundTrip(input, noise);
        AssertRoundTrip(input, []);
    }

    [TestMethod]
    public void Encode_DistancesFromOneToTheLargest_DecodeToTheInput()
    {
        byte[] head = CompressionTestInputs.Incompressible(300, 3);
        foreach (int gap in new[] { 0, 1, 2, 5, 100, 4000, 70_000 })
        {
            AssertRoundTrip([.. head, .. CompressionTestInputs.Incompressible(gap, gap), .. head], []);
        }
    }

    [TestMethod]
    public void Encode_ThatNeverLooksUpTheStaticDictionary_DecodesAlikeWithTheDictionaryAndTheBclWithout()
    {
        byte[] input = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("information government international development ", 50)));

        byte[] stream = BrotliCompoundDictionaryEncoder.Encode(input);

        CollectionAssert.AreEqual(input, BclDecode(stream));
        AssertRoundTrip(input, Dictionary);
    }

    [TestMethod]
    public void BitWriter_WritesLowBitsFirstAndCodesHighBitFirst()
    {
        BrotliBitWriter writer = new();
        writer.WriteBits(0b101, 3);
        writer.WriteCode(0b10, 2);
        writer.WriteBits(0xFFFF, 16);

        byte[] bytes = writer.ToArray();

        CollectionAssert.AreEqual(new byte[] { 0xED, 0xFF, 0b11111 }, bytes);
    }

    [TestMethod]
    public void BitWriter_WithNoBits_IsEmpty()
    {
        Assert.AreEqual(0, new BrotliBitWriter().ToArray().Length);
    }

    [TestMethod]
    public void HuffmanLengths_FillTheCodeSpaceAndRespectTheLimit()
    {
        long[] counts = [1000, 500, 250, 125, 60, 30, 15, 8, 4, 2, 1, 1, 0, 0];

        int[] lengths = BrotliHuffmanLengths.Build(counts, 5);

        Assert.IsLessThanOrEqualTo(5, lengths.Max());
        Assert.AreEqual(1.0, lengths.Where(length => length > 0).Sum(length => Math.Pow(2, -length)), 1e-12);
        Assert.AreEqual(0, lengths[12]);
    }

    [TestMethod]
    public void HuffmanLengths_OneUsedSymbol_GetsLengthOne()
    {
        CollectionAssert.AreEqual(new[] { 0, 1, 0 }, BrotliHuffmanLengths.Build([0, 9, 0], 15));
    }

    [TestMethod]
    public void CanonicalCodes_FollowTheRfcExample()
    {
        // RFC 7932 section 3.2: lengths 2, 1, 3, 3 give 10, 0, 110, 111.
        CollectionAssert.AreEqual(new[] { 0b10, 0b0, 0b110, 0b111 }, BrotliHuffmanLengths.CanonicalCodes([2, 1, 3, 3]));
    }

    [TestMethod]
    public void EncodeExplicit_IsTheInverseOfResolve()
    {
        foreach (long distance in new long[] { 1, 2, 3, 4, 5, 6, 7, 8, 100, 4095, 4096, 1 << 20, (1 << 24) + 100 })
        {
            (int symbol, int extraBits, int extraValue) = BrotliDistanceRing.EncodeExplicit(distance);
            BrotliBitWriter writer = new();
            writer.WriteBits(extraValue, extraBits);
            writer.WriteBits(0, 8);

            long resolved = new BrotliDistanceRing().Resolve(symbol, new BrotliBitReader(writer.ToArray()), 0, 0);

            Assert.AreEqual(distance, resolved);
        }
    }

    [TestMethod]
    public void EncodeInsertAndCopy_DecodesToTheLengthsGiven()
    {
        foreach (int insert in new[] { 0, 5, 6, 9, 20, 100, 500, 3000, 30_000, 100_000 })
        {
            foreach (int copy in new[] { 2, 9, 10, 40, 300, 5000, 20_000 })
            {
                (int symbol, int insertBits, int insertValue, int copyBits, int copyValue) = BrotliLengthCodes.EncodeInsertAndCopy(insert, copy);
                BrotliBitWriter writer = new();
                writer.WriteBits(insertValue, insertBits);
                writer.WriteBits(copyValue, copyBits);
                writer.WriteBits(0, 8);

                (int insertLength, int copyLength) = BrotliLengthCodes.ReadInsertAndCopyLengths(new BrotliBitReader(writer.ToArray()), symbol);

                Assert.AreEqual((insert, copy), (insertLength, copyLength));
            }
        }
    }

    private static IEnumerable<byte[]> Inputs() =>
    [
        [42],
        Encoding.ASCII.GetBytes("abcdabcdabcdabcdabcd"),
        CompressionTestInputs.Repetitive(30_000),
        CompressionTestInputs.Incompressible(5000, 1),
        CompressionTestInputs.RepeatedAfter(5000),
        Dictionary,
    ];

    private static void AssertRoundTrip(byte[] input, byte[] dictionary)
    {
        byte[] stream = BrotliCompoundDictionaryEncoder.Encode(input, dictionary);

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound, dictionary);

        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome, result.Reason);
        Assert.IsTrue(input.AsSpan().SequenceEqual(result.Output), "the decoded bytes differ from the input");
    }

    /// <summary>The window bits the stream's first bits give (RFC 7932 section 9.1).</summary>
    private static int? WindowBitsOf(byte[] stream)
    {
        BrotliBitReader reader = new(stream);
        if (reader.ReadBit() == 0)
        {
            return 16;
        }

        int high = reader.ReadBits(3);
        if (high != 0)
        {
            return 17 + high;
        }

        int low = reader.ReadBits(3);
        return low == 0 ? 17 : 8 + low;
    }

    private static byte[] BclEncode(byte[] input)
    {
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(input.Length)];
        Assert.IsTrue(BrotliEncoder.TryCompress(input, buffer, out int written, 11, 22));
        return buffer[..written];
    }

    private static byte[] BclDecode(byte[] stream)
    {
        byte[] buffer = new byte[Bound];
        Assert.AreEqual(System.Buffers.OperationStatus.Done, BrotliDecoder.TryDecompress(stream, buffer, out int written) ? System.Buffers.OperationStatus.Done : System.Buffers.OperationStatus.InvalidData);
        return buffer[..written];
    }
}
