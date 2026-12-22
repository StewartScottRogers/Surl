using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

[TestClass]
public sealed class ProviderRandomTests
{
    [TestMethod]
    public void Seeded_SameSeed_DrawsTheSameBytes()
    {
        var first = new SeededProviderRandom(42);
        var second = new SeededProviderRandom(42);

        CollectionAssert.AreEqual(
            first.NextBytes(ProviderRandomKind.AccessToken, 70),
            second.NextBytes(ProviderRandomKind.AccessToken, 70));
    }

    [TestMethod]
    public void Seeded_DifferentSeed_DrawsOtherBytes()
    {
        var first = new SeededProviderRandom(1).NextBytes(ProviderRandomKind.AccessToken, 32);
        var second = new SeededProviderRandom(2).NextBytes(ProviderRandomKind.AccessToken, 32);

        CollectionAssert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void Seeded_NextDraw_ContinuesTheStream()
    {
        var source = new SeededProviderRandom(7);

        var firstDraw = source.NextBytes(ProviderRandomKind.AccessToken, 32);
        var secondDraw = source.NextBytes(ProviderRandomKind.AccessToken, 32);

        CollectionAssert.AreNotEqual(firstDraw, secondDraw);
    }

    [TestMethod]
    public void Seeded_FirstBlock_IsHmacSha256OfTheSeedOverTheKindLabelAndBlockZero()
    {
        var key = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(key, 42);
        var message = Encoding.ASCII.GetBytes("AccessToken").Concat(new byte[8]).ToArray();

        var drawn = new SeededProviderRandom(42).NextBytes(ProviderRandomKind.AccessToken, 32);

        CollectionAssert.AreEqual(HMACSHA256.HashData(key, message), drawn);
    }

    [TestMethod]
    public void Seeded_ShorterThanABlock_IsThePrefixOfTheBlock()
    {
        var whole = new SeededProviderRandom(9).NextBytes(ProviderRandomKind.AccessToken, 32);

        var prefix = new SeededProviderRandom(9).NextBytes(ProviderRandomKind.AccessToken, 5);

        CollectionAssert.AreEqual(whole[..5], prefix);
    }

    [TestMethod]
    public void Cryptographic_TwoDraws_DifferAndHaveTheCountAsked()
    {
        var source = new CryptographicProviderRandom();

        var first = source.NextBytes(ProviderRandomKind.AccessToken, 32);
        var second = source.NextBytes(ProviderRandomKind.AccessToken, 32);

        Assert.HasCount(32, first);
        CollectionAssert.AreNotEqual(first, second);
    }
}
