using System.Security.Cryptography;
using System.Text;
using Surl.Compression;

namespace Surl.Protocol.Http;

/// <summary>
/// Which of <c>dcz</c> and <c>dcb</c> an <c>Accept-Encoding</c> asks for and the bytes of each coding (RFC 9842 sections 4 and 5;
/// RFC 9841 sections 3.2 and 7; ADR-0214 decision 4). Every body is decoded back with the dictionary.
/// </summary>
[TestClass]
public sealed class CompressionDictionaryCodingTests
{
    internal static readonly byte[] Dictionary = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("<li class=\"item\"><a href=\"/products/information\">the product information and the description</a></li>\n", 6)));

    internal static readonly byte[] Page = Encoding.ASCII.GetBytes("<ul>\n" + string.Concat(Enumerable.Range(0, 20).Select(number => $"<li class=\"item\"><a href=\"/products/information\">the product information and the description {number}</a></li>\n")) + "</ul>\n");

    [TestMethod]
    [DataRow("dcz", "dcz")]
    [DataRow("dcb", "dcb")]
    [DataRow("dcb, dcz", "dcz")]
    [DataRow("dcz, dcb", "dcz")]
    [DataRow("dcb;q=0.9, dcz;q=0.5", "dcb")]
    [DataRow("dcb;q=0.5, dcz;q=0.9", "dcz")]
    [DataRow("dcz;q=0, dcb", "dcb")]
    [DataRow("DCZ;level=1;Q=0.3, gzip", "dcz")]
    [DataRow("dcz;q=1.5, dcb;q=0.2", "dcb")]
    [DataRow("dcz;q=abc, dcb;q=0.2", "dcb")]
    [DataRow("gzip, dcb;q=0.001", "dcb")]
    public void Choose_OffersWithAQualityAboveZero_PicksTheHighestAndDczOnATie(string acceptEncoding, string expected)
    {
        Assert.AreEqual(expected, CompressionDictionaryCoding.Choose([new("Accept-Encoding", acceptEncoding)]));
    }

    [TestMethod]
    [DataRow("gzip, br")]
    [DataRow("*")]
    [DataRow("dcz;q=0, dcb;q=0")]
    [DataRow("")]
    public void Choose_NeitherOffered_IsNull(string acceptEncoding)
    {
        Assert.IsNull(CompressionDictionaryCoding.Choose([new("Accept-Encoding", acceptEncoding)]));
        Assert.IsNull(CompressionDictionaryCoding.Choose([new("X-Other", "dcz")]));
    }

    [TestMethod]
    public void Choose_OffersInTwoFields_ReadsBoth()
    {
        Assert.AreEqual("dcb", CompressionDictionaryCoding.Choose([new("accept-encoding", "gzip"), new("Accept-Encoding", "dcb")]));
    }

    [TestMethod]
    public void Encode_Dcz_IsTheSkippableFrameTheHashAndAFrameWhoseHistoryIsTheDictionary()
    {
        var hash = SHA256.HashData(Dictionary);

        var body = CompressionDictionaryCoding.Encode("dcz", Dictionary, hash, Page);

        CollectionAssert.AreEqual(new byte[] { 0x5E, 0x2A, 0x4D, 0x18, 0x20, 0x00, 0x00, 0x00 }, body[..8]);
        CollectionAssert.AreEqual(hash, body[8..40]);
        var decoded = ZstdFrameDecoder.Decode(body.AsSpan(40), Page.Length, Dictionary);
        Assert.AreEqual(DecompressionOutcome.Decompressed, decoded.Outcome, decoded.Reason);
        CollectionAssert.AreEqual(Page, decoded.Output);
        Assert.IsLessThan(ZstdFrameEncoder.Encode(Page).Length, body.Length - 40, "The dictionary did not make the frame smaller.");
    }

    [TestMethod]
    public void Encode_Dcb_IsTheMagicTheHashAndABrotliStreamThatDecodesWithTheDictionary()
    {
        var hash = SHA256.HashData(Dictionary);

        var body = CompressionDictionaryCoding.Encode("dcb", Dictionary, hash, Page);

        CollectionAssert.AreEqual(new byte[] { 0xFF, 0x44, 0x43, 0x42 }, body[..4]);
        CollectionAssert.AreEqual(hash, body[4..36]);
        var withDictionary = BrotliCompoundDictionaryDecoder.Decode(body.AsSpan(36), Page.Length, Dictionary);
        Assert.AreEqual(DecompressionOutcome.Decompressed, withDictionary.Outcome, withDictionary.Reason);
        CollectionAssert.AreEqual(Page, withDictionary.Output);
    }

    [TestMethod]
    public void Encode_Dcb_IsSmallerThanTheQualityOneBclBodyForAFileSharingTextWithTheDictionary()
    {
        var hash = SHA256.HashData(Dictionary);
        var buffer = new byte[System.IO.Compression.BrotliEncoder.GetMaxCompressedLength(Page.Length)];
        System.IO.Compression.BrotliEncoder.TryCompress(Page, buffer, out var bclLength, 1, 22);

        var body = CompressionDictionaryCoding.Encode("dcb", Dictionary, hash, Page);

        Assert.IsLessThan(bclLength, body.Length - 36, "The dictionary did not make the stream smaller.");
    }
}
