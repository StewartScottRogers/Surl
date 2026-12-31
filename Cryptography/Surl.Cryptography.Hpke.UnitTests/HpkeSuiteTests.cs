using System.Security.Cryptography;

namespace Surl.Cryptography.Hpke;

[TestClass]
public sealed class HpkeSuiteTests
{
    public static IEnumerable<object[]> EverySuite =>
        from kem in Enum.GetValues<HpkeKem>()
        from kdf in Enum.GetValues<HpkeKdf>()
        from aead in Enum.GetValues<HpkeAead>()
        select new object[] { kem, kdf, aead };

    [TestMethod]
    [DynamicData(nameof(EverySuite))]
    public void SetupBaseSThenR_EverySuite_SealsAndOpens(HpkeKem kem, HpkeKdf kdf, HpkeAead aead)
    {
        byte[] privateKey = RandomNumberGenerator.GetBytes(HpkeKeyPair.PrivateKeySize(kem));
        byte[] ephemeral = RandomNumberGenerator.GetBytes(privateKey.Length);
        // A P-521 scalar is below the curve order only when its top byte is zero.
        privateKey[0] = kem == HpkeKem.DhKemP521HkdfSha512 ? (byte)0 : (byte)(privateKey[0] & 0x7F);
        ephemeral[0] = kem == HpkeKem.DhKemP521HkdfSha512 ? (byte)0 : (byte)(ephemeral[0] & 0x7F);
        HpkeKeyPair receiverKey = new(kem, privateKey);

        HpkeContext sender = HpkeBaseMode.SetupBaseS(new HpkeSuite(kem, kdf, aead), receiverKey.PublicKey.Span, [1], ephemeral, out byte[] enc);
        HpkeContext receiver = HpkeBaseMode.SetupBaseR(receiverKey, kdf, aead, enc, [1]);
        HpkeOpenResult result = receiver.TryOpen([2], sender.Seal([2], [3, 4]), out byte[] plaintext);

        Assert.AreEqual(HpkeOpenResult.Opened, result);
        CollectionAssert.AreEqual(new byte[] { 3, 4 }, plaintext);
        CollectionAssert.AreEqual(sender.Export([5], 32), receiver.Export([5], 32));
    }

    [TestMethod]
    [DataRow((ushort)1, (ushort)1, true)]
    [DataRow((ushort)3, (ushort)3, true)]
    [DataRow((ushort)2, (ushort)2, true)]
    [DataRow((ushort)0, (ushort)1, false)]
    [DataRow((ushort)4, (ushort)1, false)]
    [DataRow((ushort)1, (ushort)0, false)]
    [DataRow((ushort)1, (ushort)0xFFFF, false)]
    public void CanSealWith_KdfAndAeadIdentifiers_SaysWhetherBothAreImplemented(ushort kdfId, ushort aeadId, bool expected) =>
        Assert.AreEqual(expected, HpkeSuite.CanSealWith(kdfId, aeadId));

    [TestMethod]
    public void SetupBaseR_KdfOrAeadNotImplemented_Throws()
    {
        HpkeKeyPair key = new(HpkeKem.DhKemX25519HkdfSha256, Rfc9180Vector.A11.PrivateKeyReceiver);
        byte[] enc = Rfc9180Vector.A11.PublicKeyEphemeral;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeBaseMode.SetupBaseR(key, (HpkeKdf)4, HpkeAead.Aes128Gcm, enc, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeBaseMode.SetupBaseR(key, HpkeKdf.HkdfSha256, (HpkeAead)0xFFFF, enc, []));
    }

    [TestMethod]
    public void SetupBaseR_NullKey_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => HpkeBaseMode.SetupBaseR(null!, HpkeKdf.HkdfSha256, HpkeAead.Aes128Gcm, [], []));

    [TestMethod]
    public void SetupBaseS_NullSuite_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => HpkeBaseMode.SetupBaseS((HpkeSuite)null!, [], [], [], out _));

    [TestMethod]
    [DataRow("too short")]
    [DataRow("compressed form")]
    [DataRow("off the curve")]
    [DataRow("x not below the prime")]
    [DataRow("y not below the prime")]
    public void SetupBaseR_NistEncThatIsNoPoint_Throws(string fault)
    {
        PublishedKeyExchange exchange = PublishedKeyExchange.P384;
        HpkeKeyPair key = new(exchange.Kem, exchange.ReceiverPrivateKey);
        byte[] enc = (byte[])exchange.Enc.Clone();
        switch (fault)
        {
            case "too short":
                enc = enc[..^1];
                break;
            case "compressed form":
                enc[0] = 2;
                break;
            case "off the curve":
                enc[^1] ^= 1;
                break;
            case "x not below the prime":
                enc.AsSpan(1, 48).Fill(0xFF);
                break;
            default:
                enc.AsSpan(49, 48).Fill(0xFF);
                break;
        }

        Assert.ThrowsExactly<CryptographicException>(() => HpkeBaseMode.SetupBaseR(key, HpkeKdf.HkdfSha384, HpkeAead.Aes128Gcm, enc, []));
    }

    [TestMethod]
    public void SetupBaseR_X448LowOrderOrShortEnc_Throws()
    {
        HpkeKeyPair key = new(HpkeKem.DhKemX448HkdfSha512, PublishedKeyExchange.X448.ReceiverPrivateKey);

        Assert.ThrowsExactly<CryptographicException>(() => HpkeBaseMode.SetupBaseR(key, HpkeKdf.HkdfSha512, HpkeAead.Aes256Gcm, new byte[56], []));
        Assert.ThrowsExactly<ArgumentException>(() => HpkeBaseMode.SetupBaseR(key, HpkeKdf.HkdfSha512, HpkeAead.Aes256Gcm, new byte[55], []));
    }
}
