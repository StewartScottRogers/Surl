using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Surl.Cryptography.Noise;

[TestClass]
public sealed class NoiseAeadTests
{
    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0, 5)]
    [DataRow(32, 0)]
    [DataRow(16, 16)]
    [DataRow(33, 17)]
    [DataRow(114, 12)]
    public void Seal_MatchesTheBclChaCha20Poly1305(int plaintextLength, int additionalDataLength)
    {
        if (!ChaCha20Poly1305.IsSupported)
        {
            Assert.Inconclusive("This platform's ChaCha20Poly1305 is not available.");
        }

        byte[] key = NoiseTestSupport.Pattern(0x01);
        byte[] plaintext = Enumerable.Range(0, plaintextLength).Select(index => (byte)(index * 7)).ToArray();
        byte[] additionalData = Enumerable.Range(0, additionalDataLength).Select(index => (byte)(index + 3)).ToArray();
        byte[] nonce = new byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), 9);
        byte[] expectedCiphertext = new byte[plaintextLength];
        byte[] expectedTag = new byte[16];
        using ChaCha20Poly1305 bcl = new(key);
        bcl.Encrypt(nonce, plaintext, expectedCiphertext, expectedTag, additionalData);

        byte[] sealedMessage = NoiseAead.Seal(key, 9, plaintext, additionalData);

        byte[] expectedSealed = [.. expectedCiphertext, .. expectedTag];
        CollectionAssert.AreEqual(expectedSealed, sealedMessage);
        CollectionAssert.AreEqual(plaintext, NoiseAead.Open(key, 9, sealedMessage, additionalData));
    }

    [TestMethod]
    public void Open_TooShortForATag_ReturnsNull()
    {
        Assert.IsNull(NoiseAead.Open(NoiseTestSupport.PresharedKey, 0, new byte[15], []));
    }

    [TestMethod]
    public void Open_WrongCounterKeyOrAdditionalData_ReturnsNull()
    {
        byte[] sealedMessage = NoiseAead.Seal(NoiseTestSupport.PresharedKey, 1, [1, 2, 3], [9]);

        Assert.IsNull(NoiseAead.Open(NoiseTestSupport.PresharedKey, 2, sealedMessage, [9]));
        Assert.IsNull(NoiseAead.Open(NoiseTestSupport.Pattern(0x02), 1, sealedMessage, [9]));
        Assert.IsNull(NoiseAead.Open(NoiseTestSupport.PresharedKey, 1, sealedMessage, [8]));
    }
}
