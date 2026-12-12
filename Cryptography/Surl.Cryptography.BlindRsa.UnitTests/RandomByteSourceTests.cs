using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class RandomByteSourceTests
{
    [TestMethod]
    public void SeededSource_SameSeed_GivesTheSameBytesHoweverTheyAreSliced()
    {
        var whole = new byte[130];
        new SeededRandomByteSource([1, 2, 3]).Fill(whole);
        var sliced = new SeededRandomByteSource([1, 2, 3]);
        var pieces = new byte[130];
        sliced.Fill(pieces.AsSpan(0, 1));
        sliced.Fill(pieces.AsSpan(1, 60));
        sliced.Fill(pieces.AsSpan(61));

        CollectionAssert.AreEqual(whole, pieces);
    }

    [TestMethod]
    public void SeededSource_FirstBlock_IsSha384OfTheSeedAndAZeroCounter()
    {
        var bytes = new byte[48];

        new SeededRandomByteSource([1, 2, 3]).Fill(bytes);

        CollectionAssert.AreEqual(SHA384.HashData([1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0]), bytes);
    }

    [TestMethod]
    public void SeededSource_SecondBlock_UsesCounterOne()
    {
        var bytes = new byte[96];

        new SeededRandomByteSource([]).Fill(bytes);

        CollectionAssert.AreEqual(SHA384.HashData([0, 0, 0, 0, 0, 0, 0, 1]), bytes[48..]);
    }

    [TestMethod]
    public void SeededSource_DifferentSeed_GivesDifferentBytes()
    {
        var first = new byte[32];
        var second = new byte[32];

        new SeededRandomByteSource([1]).Fill(first);
        new SeededRandomByteSource([2]).Fill(second);

        CollectionAssert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void SeededSource_SeedChangedAfterwards_DoesNotChangeTheStream()
    {
        var seed = new byte[] { 1 };
        var source = new SeededRandomByteSource(seed);
        seed[0] = 9;
        var bytes = new byte[8];

        source.Fill(bytes);

        CollectionAssert.AreEqual(SHA384.HashData([1, 0, 0, 0, 0, 0, 0, 0, 0])[..8], bytes);
    }

    [TestMethod]
    public void SystemSource_TwoFills_DifferAndAreNotAllZero()
    {
        var source = new SystemRandomByteSource();
        var first = new byte[32];
        var second = new byte[32];

        source.Fill(first);
        source.Fill(second);

        CollectionAssert.AreNotEqual(first, second);
        CollectionAssert.AreNotEqual(new byte[32], first);
    }

    [TestMethod]
    public void Variants_NamesSaltsAndPreparation_AreThoseOfRfc9474Section5()
    {
        Assert.AreEqual("RSABSSA-SHA384-PSS-Randomized", BlindRsaVariant.Sha384PssRandomized.Name);
        Assert.AreEqual(48, BlindRsaVariant.Sha384PssRandomized.SaltLength);
        Assert.IsTrue(BlindRsaVariant.Sha384PssRandomized.PrependsRandomPrefix);
        Assert.AreEqual("RSABSSA-SHA384-PSSZERO-Randomized", BlindRsaVariant.Sha384PssZeroRandomized.Name);
        Assert.AreEqual(0, BlindRsaVariant.Sha384PssZeroRandomized.SaltLength);
        Assert.AreEqual("RSABSSA-SHA384-PSS-Deterministic", BlindRsaVariant.Sha384PssDeterministic.Name);
        Assert.IsFalse(BlindRsaVariant.Sha384PssDeterministic.PrependsRandomPrefix);
        Assert.AreEqual("RSABSSA-SHA384-PSSZERO-Deterministic", BlindRsaVariant.Sha384PssZeroDeterministic.Name);
        Assert.AreEqual(0, BlindRsaVariant.Sha384PssZeroDeterministic.SaltLength);
        Assert.AreEqual(32, BlindRsaVariant.MessagePrefixLength);
    }
}
