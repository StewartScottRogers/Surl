using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class PssEncodingTests
{
    private const int EncodedBits = 4095;

    private static readonly byte[] Message = [10, 20, 30];

    [TestMethod]
    public void Matches_FreshEncoding_IsTrue()
    {
        var encoded = PssEncoding.Encode(Message, EncodedBits, new byte[48]);

        Assert.IsTrue(PssEncoding.Matches(Message, ToInteger(encoded), EncodedBits, 48));
    }

    [TestMethod]
    public void Matches_EncodingOfAnotherMessage_IsFalse()
    {
        var encoded = PssEncoding.Encode([1], EncodedBits, new byte[48]);

        Assert.IsFalse(PssEncoding.Matches(Message, ToInteger(encoded), EncodedBits, 48));
    }

    [TestMethod]
    public void Matches_IntegerLongerThanTheEncodedBits_IsFalse()
    {
        var tooLong = BigInteger.One << EncodedBits;

        Assert.IsFalse(PssEncoding.Matches(Message, tooLong, EncodedBits, 48));
    }

    [TestMethod]
    public void Matches_WrongTrailerByte_IsFalse()
    {
        var encoded = PssEncoding.Encode(Message, EncodedBits, new byte[48]);
        encoded[^1] = 0xbb;

        Assert.IsFalse(PssEncoding.Matches(Message, ToInteger(encoded), EncodedBits, 48));
    }

    [TestMethod]
    public void Matches_NonZeroPadding_IsFalse()
    {
        var encoded = Assemble(dataBlock => dataBlock[3] = 0x05);

        Assert.IsFalse(PssEncoding.Matches(Message, ToInteger(encoded), EncodedBits, 48));
    }

    [TestMethod]
    public void Matches_MissingSeparatorByte_IsFalse()
    {
        var encoded = Assemble(dataBlock => dataBlock[dataBlock.Length - 49] = 0x02);

        Assert.IsFalse(PssEncoding.Matches(Message, ToInteger(encoded), EncodedBits, 48));
    }

    [TestMethod]
    public void Matches_WellFormedBlockWithAnotherHash_IsFalse()
    {
        var encoded = Assemble(_ => { });

        Assert.IsFalse(PssEncoding.Matches(Message, ToInteger(encoded), EncodedBits, 48));
    }

    [TestMethod]
    public void GenerateMask_RequestedLength_IsAPrefixOfALongerMask()
    {
        var seed = new byte[] { 1, 2, 3 };

        var shortMask = PssEncoding.GenerateMask(seed, 50);
        var longMask = PssEncoding.GenerateMask(seed, 100);

        Assert.HasCount(50, shortMask);
        CollectionAssert.AreEqual(shortMask, longMask[..50]);
    }

    [TestMethod]
    public void GenerateMask_FirstBlock_IsSha384OfTheSeedAndAZeroCounter()
    {
        var seed = new byte[] { 1, 2, 3 };

        var mask = PssEncoding.GenerateMask(seed, 48);

        CollectionAssert.AreEqual(SHA384.HashData([1, 2, 3, 0, 0, 0, 0]), mask);
    }

    private static byte[] Assemble(Action<byte[]> corruptDataBlock)
    {
        var hash = new byte[48];
        var dataBlock = new byte[512 - 49];
        dataBlock[dataBlock.Length - 49] = 0x01;
        corruptDataBlock(dataBlock);
        PssEncoding.MaskDataBlock(dataBlock, hash, 1);
        return [.. dataBlock, .. hash, 0xbc];
    }

    private static BigInteger ToInteger(byte[] bytes) => new(bytes, isUnsigned: true, isBigEndian: true);
}
