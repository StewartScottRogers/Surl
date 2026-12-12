using System.IO.Compression;
using System.Text;

namespace Surl.Compression;

[TestClass]
public sealed class BrotliCompoundDictionaryDecoderTests
{
    private const int Bound = 8 * 1024 * 1024;

    private static readonly string EnglishWords =
        "the time down life left back code from with have information government international development " +
        "community national university business management environment important different following american " +
        "<html><body><div class=\"main\">Hello, World. This is it; the end, of the story.\n</div></body></html> ";

    [TestMethod]
    [DataRow(0, 10)]
    [DataRow(1, 12)]
    [DataRow(2, 16)]
    [DataRow(3, 18)]
    [DataRow(4, 22)]
    [DataRow(5, 10)]
    [DataRow(6, 16)]
    [DataRow(7, 20)]
    [DataRow(8, 22)]
    [DataRow(9, 22)]
    [DataRow(10, 22)]
    [DataRow(11, 16)]
    [DataRow(11, 22)]
    public void Decode_StreamFromTheBclEncoder_GivesTheInput(int quality, int window)
    {
        byte[][] inputs = [EnglishText(40_000), CompressionTestInputs.Repetitive(30_000), CompressionTestInputs.Incompressible(5000, quality), [], [42]];

        foreach (byte[] input in inputs)
        {
            DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, quality, window), Bound);

            Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome, result.Reason);
            CollectionAssert.AreEqual(input, result.Output);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(9)]
    public void Decode_StreamOfSeveralMetaBlocksAndBlockTypes_GivesTheInput(int quality)
    {
        byte[] input = [.. EnglishText(300_000), .. CompressionTestInputs.Incompressible(70_000, 3), .. CompressionTestInputs.Repetitive(200_000), .. EnglishText(100_000)];

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, quality, 22), Bound);

        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome, result.Reason);
        CollectionAssert.AreEqual(input, result.Output);
    }

    [TestMethod]
    public void Decode_StreamFromTheBclEncoderGivenADictionaryItDoesNotUse_GivesTheInput()
    {
        byte[] input = [.. Enumerable.Range(0, 20_000).Select(index => (byte)(0x80 + (index % 37)))];

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, 5, 18), Bound, Encoding.ASCII.GetBytes("unused dictionary bytes"));

        CollectionAssert.AreEqual(input, result.Output);
    }

    [TestMethod]
    public void Decode_CopyReachingIntoTheDictionary_GivesTheDictionaryBytes()
    {
        byte[] dictionary = Encoding.ASCII.GetBytes("hello world");
        byte[] stream = CopyStream(5, 131, dictionary.Length);

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound, dictionary);

        Assert.AreEqual("hello", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_CopyReachingIntoTheDictionaryAtItsMiddle_GivesTheBytesFromThere()
    {
        byte[] dictionary = Encoding.ASCII.GetBytes("hello world");

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(5, 131, 6), Bound, dictionary);

        Assert.AreEqual(" worl", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_CopyRunningPastTheDictionaryEnd_ContinuesFromTheOutputStart()
    {
        byte[] dictionary = Encoding.ASCII.GetBytes("abc");

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(5, 131, 3), Bound, dictionary);

        Assert.AreEqual("abcab", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_CopyReachingIntoTheDictionaryButNoneGiven_IsRefused()
    {
        byte[] stream = CopyStream(3, 129, 11);

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome);
    }

    [TestMethod]
    public void Decode_CopyBeyondTheWindowAndTheDictionary_IsAStaticDictionaryWord()
    {
        byte[] dictionary = Encoding.ASCII.GetBytes("hello world");

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(4, 130, dictionary.Length + 1), Bound, dictionary);

        Assert.AreEqual("time", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_FirstFourLetterStaticWordWithoutADictionary_IsTimeFromTheRfc()
    {
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(4, 130, 1), Bound);

        Assert.AreEqual("time", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_StaticWordWithATransform_GivesTheTransformedWord()
    {
        // Word ID 2 << 10 is the first four-letter word under transform 2, " time ".
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(6, 130, 1 + (2 << 10)), Bound);

        Assert.AreEqual(" time ", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_StaticWordWithATransformNotInTheTable_IsRefused()
    {
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(4, 130, 1 + (121 << 10)), Bound);

        Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome);
    }

    [TestMethod]
    public void Decode_StaticReferenceShorterThanFourBytes_IsRefused()
    {
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(3, 129, 1), Bound);

        Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome);
    }

    [TestMethod]
    public void Decode_StaticReferenceLongerThanTwentyFourBytes_IsRefused()
    {
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(30, 196, 1, (4, 3)), Bound);

        Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome);
    }

    [TestMethod]
    public void Decode_StaticWordLongerThanTheMetaBlockRemainder_IsRefused()
    {
        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(3, 130, 1), Bound);

        Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome);
    }

    [TestMethod]
    public void Decode_CopyLongerThanTheMetaBlockRemainder_IsRefused()
    {
        byte[] dictionary = Encoding.ASCII.GetBytes("hello world");

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(3, 131, 11), Bound, dictionary);

        Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome);
    }

    [TestMethod]
    public void Decode_OutputPastTheBound_IsOutputBoundPassed()
    {
        byte[] input = EnglishText(40_000);

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, 5, 18), input.Length - 1);

        Assert.AreEqual(DecompressionOutcome.OutputBoundPassed, result.Outcome);
        Assert.IsEmpty(result.Output);
    }

    [TestMethod]
    public void Decode_OutputExactlyTheBound_Decodes()
    {
        byte[] input = EnglishText(40_000);

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, 5, 18), input.Length);

        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome);
    }

    [TestMethod]
    public void Decode_BoundBelowAWholeMetaBlock_IsOutputBoundPassed()
    {
        byte[] input = CompressionTestInputs.Incompressible(3000, 9);

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, 5, 18), 100);

        Assert.AreEqual(DecompressionOutcome.OutputBoundPassed, result.Outcome);
    }

    [TestMethod]
    public void Decode_NegativeBound_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BrotliCompoundDictionaryDecoder.Decode([6], -1));
    }

    [TestMethod]
    public void Decode_EmptyInput_IsMalformed()
    {
        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode([], Bound).Outcome);
    }

    [TestMethod]
    public void Decode_EveryTruncationOfAStream_IsMalformedAndNeverThrows()
    {
        byte[] stream = BclEncode(EnglishText(3000), 5, 16);

        for (int length = 0; length < stream.Length; length++)
        {
            DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream.AsSpan(0, length), Bound);

            Assert.AreEqual(DecompressionOutcome.Malformed, result.Outcome, $"truncated to {length}");
        }
    }

    [TestMethod]
    public void Decode_BytesAfterTheStream_AreMalformed()
    {
        byte[] stream = [.. BclEncode(EnglishText(300), 5, 16), 0];

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_SetBitInTheFinalPadding_IsMalformed()
    {
        byte[] stream = BrotliCompoundDictionaryDecoder.Decode([0x06], Bound).Outcome == DecompressionOutcome.Decompressed ? [0xC6] : [];

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_FlippedBitsAnywhereInAStream_NeverThrowsAndNeverPassesTheBound()
    {
        byte[] original = BclEncode([.. EnglishText(4000), .. CompressionTestInputs.Incompressible(300, 1)], 6, 16);
        Random random = new(12345);

        for (int attempt = 0; attempt < 3000; attempt++)
        {
            byte[] mutated = [.. original];
            for (int flips = random.Next(1, 4); flips > 0; flips--)
            {
                mutated[random.Next(mutated.Length)] ^= (byte)(1 << random.Next(8));
            }

            DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(mutated, 20_000, EnglishWords.Select(character => (byte)character).ToArray());

            Assert.IsLessThanOrEqualTo(20_000, result.Output.Length);
        }
    }

    [TestMethod]
    public void Decode_UncompressedMetaBlock_GivesItsBytes()
    {
        byte[] stream = new BrotliTestBitWriter()
            .Write(0, 1)
            .Write(0, 1).Write(0, 2).Write(2, 16).Write(1, 1).PadToByte().WriteBytes(1, 2, 3)
            .Write(1, 1).Write(1, 1)
            .ToArray();

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result.Output);
    }

    [TestMethod]
    public void Decode_UncompressedMetaBlockWithAPaddingBitSet_IsMalformed()
    {
        byte[] stream = new BrotliTestBitWriter()
            .Write(0, 1)
            .Write(0, 1).Write(0, 2).Write(2, 16).Write(1, 1).Write(1, 1).PadToByte().WriteBytes(1, 2, 3)
            .Write(1, 1).Write(1, 1)
            .ToArray();

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_MetadataMetaBlock_IsSkipped()
    {
        byte[] stream = new BrotliTestBitWriter()
            .Write(0, 1)
            .Write(0, 1).Write(3, 2).Write(0, 1).Write(1, 2).Write(1, 8).PadToByte().WriteBytes(9, 9)
            .Write(1, 1).Write(1, 1)
            .ToArray();

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual(DecompressionOutcome.Decompressed, result.Outcome);
        Assert.IsEmpty(result.Output);
    }

    [TestMethod]
    public void Decode_MetadataMetaBlockWithoutLength_IsSkipped()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0, 1).Write(1, 1).Write(0, 1).Write(3, 2).Write(0, 1).Write(0, 2).ToArray();

        Assert.AreEqual(DecompressionOutcome.Decompressed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_MetadataWithItsReservedBitSet_IsMalformed()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0, 1).Write(0, 1).Write(3, 2).Write(1, 1).Write(0, 2).PadToByte().ToArray();

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_MetadataLengthWithALeadingZeroByte_IsMalformed()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0, 1).Write(0, 1).Write(3, 2).Write(0, 1).Write(2, 2).Write(0, 16).PadToByte().WriteBytes(9).ToArray();

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_MetadataLongerThanTheInput_IsMalformed()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0, 1).Write(0, 1).Write(3, 2).Write(0, 1).Write(1, 2).Write(200, 8).PadToByte().WriteBytes(9).ToArray();

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_LengthWithALeadingZeroNibble_IsMalformed()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0, 1).Write(0, 1).Write(1, 2).Write(0x0FFFF, 20).ToArray();

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_FiveNibbleLengthWithItsLastNibbleSet_IsRead()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0, 1).Write(0, 1).Write(1, 2).Write(0x10003, 20).Write(1, 1).PadToByte().WriteBytes(new byte[0x10004]).Write(1, 1).Write(1, 1).ToArray();

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual(0x10004, result.Output.Length);
    }

    [TestMethod]
    [DataRow(0b0011)]
    [DataRow(0b1111)]
    public void Decode_WindowSizeFromTheHeader_IsAccepted(int bits)
    {
        byte[] stream = new BrotliTestBitWriter().Write(bits, 4).Write(1, 1).Write(1, 1).ToArray();

        Assert.AreEqual(DecompressionOutcome.Decompressed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    [DataRow(0b0000001)]
    [DataRow(0b0100001)]
    [DataRow(0b1110001)]
    public void Decode_SevenBitWindowSizeFromTheHeader_IsAccepted(int bits)
    {
        byte[] stream = new BrotliTestBitWriter().Write(bits, 7).Write(1, 1).Write(1, 1).ToArray();

        Assert.AreEqual(DecompressionOutcome.Decompressed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_InvalidWindowSizePattern_IsMalformed()
    {
        byte[] stream = new BrotliTestBitWriter().Write(0b0010001, 7).Write(1, 1).Write(1, 1).ToArray();

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_CopyDistanceBeyondTheWindow_ReadsTheStaticDictionaryNotTheOutput()
    {
        // Window 10 bits is 1008 bytes; after 1100 bytes of output a distance of 1050 is past the window.
        byte[] input = [.. CompressionTestInputs.Incompressible(1100, 4), .. CompressionTestInputs.Incompressible(100, 4)];

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(BclEncode(input, 5, 10), Bound);

        CollectionAssert.AreEqual(input, result.Output);
    }

    [TestMethod]
    public void Decode_DistanceEqualToTheDictionaryLength_ReadsItsFirstBytes()
    {
        byte[] dictionary = Encoding.ASCII.GetBytes("xyz");

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(CopyStream(2, 128, 3), Bound, dictionary);

        Assert.AreEqual("xy", Encoding.ASCII.GetString(result.Output));
    }

    private static byte[] CopyStream(int length, int insertAndCopySymbol, long distance, (int Value, int Bits) copyExtra = default)
    {
        (int symbol, int extraCount, int extra) = BrotliTestBitWriter.DistanceSymbolFor(distance);
        return BrotliTestBitWriter.OneCodeStream(length, 0, insertAndCopySymbol, symbol, 0, 0, writer => writer.Write(copyExtra.Value, copyExtra.Bits).Write(extra, extraCount));
    }
    private static byte[] EnglishText(int length)
    {
        byte[] bytes = new byte[length];
        Random random = new(7);
        string[] words = EnglishWords.Split(' ');
        int position = 0;
        while (position < length)
        {
            byte[] word = Encoding.ASCII.GetBytes(words[random.Next(words.Length)] + " ");
            int take = Math.Min(word.Length, length - position);
            word.AsSpan(0, take).CopyTo(bytes.AsSpan(position));
            position += take;
        }

        return bytes;
    }

    private static byte[] BclEncode(byte[] input, int quality, int window)
    {
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(input.Length)];
        Assert.IsTrue(BrotliEncoder.TryCompress(input, buffer, out int written, quality, window));
        return buffer.AsSpan(0, written).ToArray();
    }
}
