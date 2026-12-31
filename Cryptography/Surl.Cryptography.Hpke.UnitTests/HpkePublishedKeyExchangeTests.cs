using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.Cryptography.Hpke;

/// <summary>
/// DHKEM(P-384), DHKEM(X448) and HKDF-SHA384, which RFC 9180 Appendix A has no vector for: the shared Diffie-Hellman
/// value is a published one, and the key schedule over it is written here again from RFC 9180 sections 4 and 5.1.
/// </summary>
[TestClass]
public sealed class HpkePublishedKeyExchangeTests
{
    private static readonly byte[] Info = "Ode on a Grecian Urn"u8.ToArray();

    [TestMethod]
    [DataRow(HpkeKem.DhKemP384HkdfSha384, HpkeKdf.HkdfSha384, HpkeAead.Aes256Gcm)]
    [DataRow(HpkeKem.DhKemP384HkdfSha384, HpkeKdf.HkdfSha256, HpkeAead.Aes128Gcm)]
    [DataRow(HpkeKem.DhKemX448HkdfSha512, HpkeKdf.HkdfSha512, HpkeAead.ChaCha20Poly1305)]
    [DataRow(HpkeKem.DhKemX448HkdfSha512, HpkeKdf.HkdfSha384, HpkeAead.Aes256Gcm)]
    public void SetupBaseRAndS_PublishedExchange_RunTheSpecificationsKeySchedule(HpkeKem kem, HpkeKdf kdf, HpkeAead aead)
    {
        PublishedKeyExchange exchange = kem == HpkeKem.DhKemP384HkdfSha384 ? PublishedKeyExchange.P384 : PublishedKeyExchange.X448;
        (byte[] key, byte[] baseNonce, byte[] exporterSecret) = ExpectedSchedule(exchange, kdf, aead);

        HpkeContext receiver = HpkeBaseMode.SetupBaseR(
            new HpkeKeyPair(kem, exchange.ReceiverPrivateKey), kdf, aead, exchange.Enc, Info);
        HpkeContext sender = HpkeBaseMode.SetupBaseS(
            new HpkeSuite(kem, kdf, aead), exchange.ReceiverPublicKey, Info, exchange.EphemeralPrivateKey, out byte[] enc);

        CollectionAssert.AreEqual(exchange.Enc, enc);
        foreach (HpkeContext context in new[] { receiver, sender })
        {
            CollectionAssert.AreEqual(key, context.Key);
            CollectionAssert.AreEqual(baseNonce, context.BaseNonce);
            CollectionAssert.AreEqual(exporterSecret, context.ExporterSecret);
        }
    }

    [TestMethod]
    public void Export_Sha384Context_AllowsUpTo255HashLengths()
    {
        PublishedKeyExchange exchange = PublishedKeyExchange.P384;
        HpkeContext context = HpkeBaseMode.SetupBaseR(
            new HpkeKeyPair(exchange.Kem, exchange.ReceiverPrivateKey), HpkeKdf.HkdfSha384, HpkeAead.Aes128Gcm, exchange.Enc, Info);

        Assert.HasCount(255 * 48, context.Export([], 255 * 48));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.Export([], (255 * 48) + 1));
    }

    private static (byte[] Key, byte[] BaseNonce, byte[] ExporterSecret) ExpectedSchedule(
        PublishedKeyExchange exchange, HpkeKdf kdf, HpkeAead aead)
    {
        (HashAlgorithmName kemHash, int secretSize) = exchange.Kem == HpkeKem.DhKemP384HkdfSha384
            ? (HashAlgorithmName.SHA384, 48)
            : (HashAlgorithmName.SHA512, 64);
        byte[] kemSuite = [.. "KEM"u8, .. Id((ushort)exchange.Kem)];
        byte[] sharedSecret = Expand(
            kemHash,
            kemSuite,
            Extract(kemHash, kemSuite, [], "eae_prk", exchange.DiffieHellman),
            "shared_secret",
            [.. exchange.Enc, .. exchange.ReceiverPublicKey],
            secretSize);

        (HashAlgorithmName hash, int hashSize) = kdf switch
        {
            HpkeKdf.HkdfSha256 => (HashAlgorithmName.SHA256, 32),
            HpkeKdf.HkdfSha384 => (HashAlgorithmName.SHA384, 48),
            _ => (HashAlgorithmName.SHA512, 64),
        };
        byte[] suite = [.. "HPKE"u8, .. Id((ushort)exchange.Kem), .. Id((ushort)kdf), .. Id((ushort)aead)];
        byte[] context = [0, .. Extract(hash, suite, [], "psk_id_hash", []), .. Extract(hash, suite, [], "info_hash", Info)];
        byte[] secret = Extract(hash, suite, sharedSecret, "secret", []);
        return (
            Expand(hash, suite, secret, "key", context, aead == HpkeAead.Aes128Gcm ? 16 : 32),
            Expand(hash, suite, secret, "base_nonce", context, 12),
            Expand(hash, suite, secret, "exp", context, hashSize));
    }

    private static byte[] Id(ushort value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Extract(HashAlgorithmName hash, byte[] suite, byte[] salt, string label, byte[] input) =>
        HKDF.Extract(hash, [.. "HPKE-v1"u8, .. suite, .. Encoding.ASCII.GetBytes(label), .. input], salt);

    private static byte[] Expand(HashAlgorithmName hash, byte[] suite, byte[] key, string label, byte[] info, int length) =>
        HKDF.Expand(hash, key, length, [.. Id((ushort)length), .. "HPKE-v1"u8, .. suite, .. Encoding.ASCII.GetBytes(label), .. info]);
}
