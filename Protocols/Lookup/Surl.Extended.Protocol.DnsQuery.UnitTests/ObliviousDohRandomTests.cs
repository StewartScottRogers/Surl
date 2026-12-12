using System.Security.Cryptography;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>The two <see cref="IObliviousDohRandom" /> implementations (ADR-0222 decision 7).</summary>
[TestClass]
public sealed class ObliviousDohRandomTests
{
    [TestMethod]
    public void Cryptographic_NextBytes_ReturnsTheCountAndDiffersEachDraw()
    {
        CryptographicObliviousDohRandom random = new();

        byte[] first = random.NextBytes(ObliviousDohRandomKind.Key, 32);
        byte[] second = random.NextBytes(ObliviousDohRandomKind.Key, 32);

        Assert.HasCount(32, first);
        CollectionAssert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void Seeded_FirstBlock_IsHmacSha256OverTheSeedLabelAndCounterZero()
    {
        byte[] seedKey = [0, 0, 0, 0, 0, 0, 0, 7];
        byte[] message = [.. "ResponseNonce"u8, 0, 0, 0, 0, 0, 0, 0, 0];

        byte[] drawn = new SeededObliviousDohRandom(7).NextBytes(ObliviousDohRandomKind.ResponseNonce, 16);

        CollectionAssert.AreEqual(HMACSHA256.HashData(seedKey, message)[..16], drawn);
    }

    [TestMethod]
    public void Seeded_TheSameSeed_GivesTheSameStream()
    {
        byte[] first = new SeededObliviousDohRandom(42).NextBytes(ObliviousDohRandomKind.Key, 70);
        byte[] second = new SeededObliviousDohRandom(42).NextBytes(ObliviousDohRandomKind.Key, 70);

        Assert.HasCount(70, first);
        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Seeded_ASecondDraw_ContinuesTheStreamAndAKindHasItsOwn()
    {
        SeededObliviousDohRandom random = new(42);

        byte[] first = random.NextBytes(ObliviousDohRandomKind.Key, 32);
        byte[] second = random.NextBytes(ObliviousDohRandomKind.Key, 32);
        byte[] otherKind = random.NextBytes(ObliviousDohRandomKind.ResponseNonce, 32);

        CollectionAssert.AreNotEqual(first, second);
        CollectionAssert.AreNotEqual(first, otherKind);
        CollectionAssert.AreEqual(first, new SeededObliviousDohRandom(42).NextBytes(ObliviousDohRandomKind.Key, 32));
    }

    [TestMethod]
    public void Seeded_ADifferentSeed_GivesADifferentStream()
    {
        CollectionAssert.AreNotEqual(
            new SeededObliviousDohRandom(1).NextBytes(ObliviousDohRandomKind.Key, 32),
            new SeededObliviousDohRandom(2).NextBytes(ObliviousDohRandomKind.Key, 32));
    }
}
