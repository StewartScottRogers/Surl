using System.Security.Cryptography;

namespace Surl.Cryptography.Hpke;

[TestClass]
public sealed class HpkeKeyPairTests
{
    private const string P256Order = "FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551";

    [TestMethod]
    [DataRow(HpkeKem.DhKemP256HkdfSha256, 32, 65)]
    [DataRow(HpkeKem.DhKemP384HkdfSha384, 48, 97)]
    [DataRow(HpkeKem.DhKemP521HkdfSha512, 66, 133)]
    [DataRow(HpkeKem.DhKemX25519HkdfSha256, 32, 32)]
    [DataRow(HpkeKem.DhKemX448HkdfSha512, 56, 56)]
    public void Sizes_EachKem_AreRfc9180Table2s(HpkeKem kem, int privateKeySize, int publicKeySize)
    {
        Assert.AreEqual(privateKeySize, HpkeKeyPair.PrivateKeySize(kem));
        Assert.AreEqual(publicKeySize, HpkeKeyPair.PublicKeySize(kem));
    }

    [TestMethod]
    public void Sizes_KemThatIsNotImplemented_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeKeyPair.PrivateKeySize((HpkeKem)0x0013));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeKeyPair.PublicKeySize((HpkeKem)0x0013));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HpkeKeyPair((HpkeKem)0x0013, new byte[32]));
    }

    [TestMethod]
    public void Constructor_P384PrivateKeyOfRfc5903_DerivesItsPublicPoint()
    {
        HpkeKeyPair pair = new(HpkeKem.DhKemP384HkdfSha384, PublishedKeyExchange.P384.EphemeralPrivateKey);

        CollectionAssert.AreEqual(PublishedKeyExchange.P384.Enc, pair.PublicKey.ToArray());
    }

    [TestMethod]
    public void Constructor_X448PrivateKeyOfRfc7748_DerivesItsPublicKey()
    {
        HpkeKeyPair pair = new(HpkeKem.DhKemX448HkdfSha512, PublishedKeyExchange.X448.EphemeralPrivateKey);

        CollectionAssert.AreEqual(PublishedKeyExchange.X448.Enc, pair.PublicKey.ToArray());
    }

    [TestMethod]
    [DataRow(HpkeKem.DhKemP256HkdfSha256)]
    [DataRow(HpkeKem.DhKemP384HkdfSha384)]
    [DataRow(HpkeKem.DhKemP521HkdfSha512)]
    public void Constructor_NistKeyTheBclMade_DerivesTheBclsPublicPoint(HpkeKem kem)
    {
        ECCurve curve = kem switch
        {
            HpkeKem.DhKemP256HkdfSha256 => ECCurve.NamedCurves.nistP256,
            HpkeKem.DhKemP384HkdfSha384 => ECCurve.NamedCurves.nistP384,
            _ => ECCurve.NamedCurves.nistP521,
        };
        using ECDiffieHellman key = ECDiffieHellman.Create(curve);
        ECParameters parameters = key.ExportParameters(includePrivateParameters: true);

        HpkeKeyPair pair = new(kem, parameters.D);

        byte[] expected = [0x04, .. parameters.Q.X!, .. parameters.Q.Y!];
        CollectionAssert.AreEqual(expected, pair.PublicKey.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("0000000000000000000000000000000000000000000000000000000000000000")]
    [DataRow(P256Order)]
    [DataRow("01")]
    public void Constructor_NistPrivateKeyThatIsNotAScalarOfTheCurve_Throws(string privateKeyHex) =>
        Assert.ThrowsExactly<ArgumentException>(() => new HpkeKeyPair(HpkeKem.DhKemP256HkdfSha256, Convert.FromHexString(privateKeyHex)));

    [TestMethod]
    [DataRow(HpkeKem.DhKemX25519HkdfSha256)]
    [DataRow(HpkeKem.DhKemX448HkdfSha512)]
    public void Constructor_MontgomeryKeyOfTheWrongLength_Throws(HpkeKem kem) =>
        Assert.ThrowsExactly<ArgumentException>(() => new HpkeKeyPair(kem, new byte[31]));
}
