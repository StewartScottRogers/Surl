using System.Security.Cryptography;
using System.Text;

namespace Surl.Compression;

/// <summary>The tables RFC 7932 prints, pinned to the lengths and CRC-32 values the RFC gives for them.</summary>
[TestClass]
public sealed class BrotliTablesTests
{
    [TestMethod]
    public void StaticDictionary_Bytes_AreTheRfcAppendixAData()
    {
        ReadOnlySpan<byte> bytes = BrotliStaticDictionary.Bytes;

        Assert.AreEqual(122_784, bytes.Length);
        Assert.AreEqual(0x5136CB04u, Crc32(bytes), "the CRC-32 RFC 7932 appendix A gives");
        Assert.AreEqual("20E42EB1B511C21806D4D227D07E5DD06877D8CE7B3A817F378F313653F35C70", Convert.ToHexString(SHA256.HashData(bytes)));
    }

    [TestMethod]
    public void StaticDictionary_WordsByLength_StartWhereTheRfcSaysTheyDo()
    {
        Assert.AreEqual("time", Encoding.ASCII.GetString(BrotliStaticDictionary.Word(4, 0)));
        Assert.AreEqual("down", Encoding.ASCII.GetString(BrotliStaticDictionary.Word(4, 1)));
        Assert.AreEqual(1024, BrotliStaticDictionary.WordCount(4));
        Assert.AreEqual(32, BrotliStaticDictionary.WordCount(24));
        Assert.AreEqual(10, BrotliStaticDictionary.WordIndexBits(4));
        Assert.AreEqual(BrotliStaticDictionary.Size, Enumerable.Range(4, 21).Sum(length => length * BrotliStaticDictionary.WordCount(length)));
    }

    [TestMethod]
    public void ContextLookup_Tables_AreTheRfcsLut0Lut1AndLut2()
    {
        Assert.AreEqual(0x8E91EFB7u, Crc32(BrotliContextLookup.Lut0));
        Assert.AreEqual(0xD01A32F4u, Crc32(BrotliContextLookup.Lut1));
        Assert.AreEqual(0x0DD7A0D6u, Crc32(BrotliContextLookup.Lut2));
    }

    [TestMethod]
    public void ContextId_ByMode_FollowsSection71()
    {
        Assert.AreEqual(0x25, BrotliContextLookup.ContextId(0, 0xA5, 0xFF));
        Assert.AreEqual(63, BrotliContextLookup.ContextId(1, 0xFF, 0));
        Assert.AreEqual(BrotliContextLookup.Lut0['a'] | BrotliContextLookup.Lut1[' '], BrotliContextLookup.ContextId(2, (byte)'a', (byte)' '));
        Assert.AreEqual((BrotliContextLookup.Lut2[200] << 3) | BrotliContextLookup.Lut2[3], BrotliContextLookup.ContextId(3, 200, 3));
    }

    [TestMethod]
    public void WordTransforms_AsBytes_AreTheRfcsSequenceOf648Bytes()
    {
        List<byte> bytes = [];
        foreach (BrotliWordTransform transform in BrotliWordTransforms.All)
        {
            int kind = transform.Kind switch
            {
                BrotliTransformKind.Identity => 0,
                BrotliTransformKind.FermentFirst => 1,
                BrotliTransformKind.FermentAll => 2,
                BrotliTransformKind.OmitFirst => 2 + transform.OmittedBytes,
                _ => 11 + transform.OmittedBytes,
            };
            bytes.AddRange([.. transform.Prefix, 0, (byte)kind, .. transform.Suffix, 0]);
        }

        Assert.AreEqual(BrotliWordTransforms.Count, BrotliWordTransforms.All.Length);
        Assert.AreEqual(648, bytes.Count);
        Assert.AreEqual(0x3D965F81u, Crc32(bytes.ToArray()));
    }

    [TestMethod]
    [DataRow(4, "time", "Time ")]
    [DataRow(44, "time", "TIME")]
    [DataRow(1, "time", "time ")]
    [DataRow(2, "time", " time ")]
    [DataRow(3, "time", "ime")]
    [DataRow(12, "time", "tim")]
    [DataRow(54, "time", "")]
    [DataRow(64, "time", "")]
    [DataRow(49, "play", "pla" + "ing ")]
    [DataRow(62, "time", " the time of ")]
    public void Apply_ByTransformId_GivesTheRfcsForm(int id, string word, string expected)
    {
        byte[] result = BrotliWordTransforms.All[id].Apply(Encoding.ASCII.GetBytes(word));

        Assert.AreEqual(expected, Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Apply_PrefixWithNonAsciiBytes_KeepsEachByte()
    {
        byte[] result = BrotliWordTransforms.All[102].Apply(Encoding.ASCII.GetBytes("time"));

        CollectionAssert.AreEqual(new byte[] { 0xC2, 0xA0, (byte)'t', (byte)'i', (byte)'m', (byte)'e' }, result);
    }

    [TestMethod]
    public void Apply_FermentFirstOnLettersAndOthers_ChangesOnlyLowerCaseLetters()
    {
        BrotliWordTransform fermentFirst = BrotliWordTransforms.All[9];

        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("1a"), fermentFirst.Apply(Encoding.ASCII.GetBytes("1a")));
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("Zb"), fermentFirst.Apply(Encoding.ASCII.GetBytes("Zb")));
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("Ab"), fermentFirst.Apply(Encoding.ASCII.GetBytes("ab")));
        CollectionAssert.AreEqual(Array.Empty<byte>(), fermentFirst.Apply([]));
    }

    [TestMethod]
    public void Apply_FermentOnTwoAndThreeByteCharacters_ChangesTheLastByteOfTheLead()
    {
        BrotliWordTransform fermentAll = BrotliWordTransforms.All[44];

        CollectionAssert.AreEqual(new byte[] { 0xC3, 0x89 }, fermentAll.Apply([0xC3, 0xA9]));
        CollectionAssert.AreEqual(new byte[] { 0xC3 }, fermentAll.Apply([0xC3]));
        CollectionAssert.AreEqual(new byte[] { 0xE2, 0x80, 0x9C }, fermentAll.Apply([0xE2, 0x80, 0x99]));
        CollectionAssert.AreEqual(new byte[] { 0xE2, 0x80 }, fermentAll.Apply([0xE2, 0x80]));
    }

    [TestMethod]
    public void LengthCodes_AtTheEndsOfTheAlphabet_AreTheRfcsRanges()
    {
        Assert.AreEqual((0, 2), BrotliLengthCodes.ReadInsertAndCopyLengths(new BrotliBitReader([0]), 0));
        Assert.AreEqual((22594 + 16_777_215, 9), BrotliLengthCodes.ReadInsertAndCopyLengths(new BrotliBitReader(AllOnes(8)), 511));
        Assert.AreEqual((16_799_809, 16_779_333), BrotliLengthCodes.ReadInsertAndCopyLengths(new BrotliBitReader(AllOnes(8)), 703));
    }

    private static byte[] AllOnes(int length) => [.. Enumerable.Repeat((byte)0xFF, length)];
    /// <summary>The RFC's appendix C.</summary>
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in bytes)
        {
            uint c = (crc ^ value) & 0xFF;
            for (int bit = 0; bit < 8; bit++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            crc = c ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFF;
    }
}
