using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class PrivacyPassRandomTests
{
    private static byte[] Draw(IPrivacyPassRandom random, int length)
    {
        var bytes = new byte[length];
        random.NextBytes(bytes);
        return bytes;
    }

    [TestMethod]
    public void Seeded_TheSameSeedAndLabel_RepeatsAndAnotherLabelOrSeedDiffers()
    {
        var first = Draw(new SeededPrivacyPassRandom(5, "key"), 100);

        CollectionAssert.AreEqual(first, Draw(new SeededPrivacyPassRandom(5, "key"), 100));
        CollectionAssert.AreNotEqual(first, Draw(new SeededPrivacyPassRandom(5, "nonce"), 100));
        CollectionAssert.AreNotEqual(first, Draw(new SeededPrivacyPassRandom(6, "key"), 100));
    }

    [TestMethod]
    public void Seeded_TheStream_IsHmacSha256InCounterModeAndIndependentOfHowItIsChunked()
    {
        var key = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(key, 5);
        var expected = new List<byte>();
        for (long block = 0; block < 3; block++)
        {
            var message = Encoding.UTF8.GetBytes("key").Concat(new byte[8]).ToArray();
            BinaryPrimitives.WriteInt64BigEndian(message.AsSpan(3), block);
            expected.AddRange(HMACSHA256.HashData(key, message));
        }

        var chunked = new SeededPrivacyPassRandom(5, "key");
        var pieces = Draw(chunked, 10).Concat(Draw(chunked, 30)).Concat(Draw(chunked, 40)).ToArray();

        CollectionAssert.AreEqual(expected.Take(80).ToArray(), pieces);
    }

    [TestMethod]
    public void Seeded_ABadSeedOrLabel_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SeededPrivacyPassRandom(-1, "key"));
        Assert.ThrowsExactly<ArgumentException>(() => new SeededPrivacyPassRandom(1, ""));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SeededPrivacyPassRandom(1, null!));
    }

    [TestMethod]
    public void Cryptographic_TwoDraws_Differ()
    {
        var random = new CryptographicPrivacyPassRandom();

        CollectionAssert.AreNotEqual(Draw(random, 32), Draw(random, 32));
    }

    [TestMethod]
    public void ByteSource_FillsFromTheWrappedSource_AndRefusesNull()
    {
        var source = new PrivacyPassRandomByteSource(new SeededPrivacyPassRandom(1, "x"));
        var bytes = new byte[16];

        source.Fill(bytes);

        CollectionAssert.AreEqual(Draw(new SeededPrivacyPassRandom(1, "x"), 16), bytes);
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassRandomByteSource(null!));
    }
}
