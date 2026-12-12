using System.Text;

namespace Surl.Compression;

/// <summary>Streams written bit by bit from RFC 7932 and RFC 9841, for what an encoder never writes.</summary>
[TestClass]
public sealed class BrotliHandMadeStreamTests
{
    private const int Bound = 1 << 20;

    [TestMethod]
    public void Decode_DirectDistanceCodesReachingIntoTheDictionary_GiveTheDictionaryBytes()
    {
        byte[] stream = BrotliTestBitWriter.OneCodeStream(5, 0, 131, 26, 0, 11, _ => { });

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound, Encoding.ASCII.GetBytes("hello world"));

        Assert.AreEqual("hello", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_DistanceWithPostfixBitsAndDirectCodes_IsComputedFromTheFormula()
    {
        // NPOSTFIX 1, NDIRECT 2: symbol 22 with 2 extra bits of 0 is distance ((4 + 0) << 1) + 0 + 2 + 1 = 11.
        byte[] stream = BrotliTestBitWriter.OneCodeStream(5, 0, 131, 22, 1, 2, writer => writer.Write(0, 2));

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound, Encoding.ASCII.GetBytes("hello world"));

        Assert.AreEqual("hello", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_SpecialDistanceSymbolAdjustingTheLastDistance_CopiesFromThere()
    {
        byte[] stream = TwoCommandStream(secondDistanceSymbol: 5, secondDistanceCode: "0");

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual("xxxxx", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_SpecialDistanceSymbolMakingZero_IsMalformed()
    {
        byte[] stream = TwoCommandStream(secondDistanceSymbol: 4, secondDistanceCode: "0");

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_SimpleCodeNamingASymbolTwice_IsMalformed()
    {
        BrotliTestBitWriter writer = Header(2).Write(0, 1).Write(0, 1).WriteSimpleCode(8, 5, 5);

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(writer.ToArray(), Bound).Outcome);
    }

    [TestMethod]
    public void Decode_SimpleCodeNamingASymbolOutsideItsAlphabet_IsMalformed()
    {
        BrotliTestBitWriter writer = Header(2).Write(0, 1).Write(0, 1).WriteLoneSymbolCode(0, 8).WriteLoneSymbolCode(800, 10);

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(writer.ToArray(), Bound).Outcome);
    }

    [TestMethod]
    public void Decode_ContextMapWithMoveToFront_PicksEachLiteralsTreeFromTheUndoneMap()
    {
        byte[] stream = TwoTreeLiteralStream(moveToFront: 1, writeMap: writer => writer.Write(1, 1).Write(5, 4).WriteLoneSymbolCode(7, 3));

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual("ab", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_ContextMapWithoutMoveToFront_PicksTheSameTreeEveryTime()
    {
        byte[] stream = TwoTreeLiteralStream(moveToFront: 0, writeMap: writer => writer.Write(1, 1).Write(5, 4).WriteLoneSymbolCode(7, 3));

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual("aa", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_ContextMapWithoutRunLengthCoding_ReadsEachEntryAsASymbol()
    {
        byte[] stream = TwoTreeLiteralStream(moveToFront: 0, writeMap: writer => writer.Write(0, 1).WriteLoneSymbolCode(1, 1));

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual("aa", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void Decode_ContextMapRunOfZerosPastItsEnd_IsMalformed()
    {
        byte[] stream = TwoTreeLiteralStream(moveToFront: 0, writeMap: writer => writer.Write(1, 1).Write(5, 4).WriteLoneSymbolCode(6, 3).Write(1, 6));

        Assert.AreEqual(DecompressionOutcome.Malformed, BrotliCompoundDictionaryDecoder.Decode(stream, Bound).Outcome);
    }

    [TestMethod]
    public void Decode_ContextMapRunOfZerosFillingTheMap_GivesTheFirstTree()
    {
        byte[] stream = TwoTreeLiteralStream(moveToFront: 0, writeMap: writer => writer.Write(1, 1).Write(5, 4).WriteLoneSymbolCode(6, 3).Write(0, 6));

        DecompressionResult result = BrotliCompoundDictionaryDecoder.Decode(stream, Bound);

        Assert.AreEqual("bb", Encoding.ASCII.GetString(result.Output));
    }

    [TestMethod]
    public void NextItemType_BlockSwitchesByPreviousNextAndExplicitTypes_FollowSection6()
    {
        BrotliTestBitWriter writer = new();
        writer.Write(1, 1).Write(1, 3).Write(0, 1);
        writer.WriteSimpleCode(3, 1, 0, 4, 3);
        writer.WriteLoneSymbolCode(0, 5);
        writer.Write(0, 2);
        foreach (string symbolCode in new[] { "01", "00", "01", "01", "01", "11", "10" })
        {
            writer.WriteCodeBits(symbolCode).Write(0, 2);
        }

        BrotliBitReader reader = new(writer.ToArray());
        BrotliBlockCategory category = BrotliBlockCategory.Read(reader);
        List<int> types = [category.NextItemType(reader)];
        for (int switches = 0; switches < 7; switches++)
        {
            types.Add(category.NextItemType(reader));
        }

        Assert.AreEqual(3, category.TypeCount);
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 1, 2, 0, 2, 1 }, types);
    }

    /// <summary>Last meta-block header, one block type in each category, up to and including the literal context mode.</summary>
    private static BrotliTestBitWriter Header(int length, int directCodes = 0)
    {
        BrotliTestBitWriter writer = new();
        writer.Write(0, 1).Write(1, 1).Write(0, 1).Write(0, 2).Write(length - 1, 16).Write(0, 3);
        return writer.Write(0, 2).Write(directCodes, 4).Write(0, 2);
    }

    /// <summary>
    /// Two commands over the one literal 'x': the first inserts it and copies 2 from distance 1 (direct code), the
    /// second copies 2 by <paramref name="secondDistanceSymbol"/>, written as <paramref name="secondDistanceCode"/>.
    /// </summary>
    private static byte[] TwoCommandStream(int secondDistanceSymbol, string secondDistanceCode)
    {
        BrotliTestBitWriter writer = Header(5, directCodes: 1).Write(0, 1).Write(0, 1);
        writer.WriteLoneSymbolCode('x', 8);
        writer.WriteSimpleCode(10, 128, 136);
        writer.WriteSimpleCode(7, secondDistanceSymbol, 16);
        writer.WriteCodeBits("1").WriteCodeBits("1");
        writer.WriteCodeBits("0").WriteCodeBits(secondDistanceCode);
        return writer.ToArray();
    }

    /// <summary>
    /// Two literal trees, 'b' then 'a', with the literal context map <paramref name="writeMap"/> writes, then
    /// <paramref name="moveToFront"/>; one command inserts the two literals.
    /// </summary>
    private static byte[] TwoTreeLiteralStream(int moveToFront, Action<BrotliTestBitWriter> writeMap)
    {
        BrotliTestBitWriter writer = Header(2);
        writer.Write(1, 1).Write(0, 3);
        writeMap(writer);
        writer.Write(moveToFront, 1).Write(0, 1);
        writer.WriteLoneSymbolCode('b', 8);
        writer.WriteLoneSymbolCode('a', 8);
        writer.WriteLoneSymbolCode(16, 10);
        writer.WriteLoneSymbolCode(0, 6);
        return writer.ToArray();
    }
}
