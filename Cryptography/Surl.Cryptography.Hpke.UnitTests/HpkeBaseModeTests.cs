using System.Security.Cryptography;

namespace Surl.Cryptography.Hpke;

[TestClass]
public sealed class HpkeBaseModeTests
{
    public static IEnumerable<Rfc9180Vector> Vectors => [Rfc9180Vector.A11, Rfc9180Vector.A21];

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void SetupBaseR_RfcVector_ReproducesKeyScheduleOutputs(Rfc9180Vector vector)
    {
        HpkeContext context = HpkeBaseMode.SetupBaseR(
            vector.PublicKeyEphemeral, vector.PrivateKeyReceiver, vector.Info, vector.Aead);

        CollectionAssert.AreEqual(vector.Key, context.Key);
        CollectionAssert.AreEqual(vector.BaseNonce, context.BaseNonce);
        CollectionAssert.AreEqual(vector.ExporterSecret, context.ExporterSecret);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void SetupBaseS_RfcVector_ReproducesEncAndKeyScheduleOutputs(Rfc9180Vector vector)
    {
        HpkeContext context = HpkeBaseMode.SetupBaseS(
            vector.PublicKeyReceiver, vector.Info, vector.Aead, vector.PrivateKeyEphemeral, out byte[] enc);

        CollectionAssert.AreEqual(vector.PublicKeyEphemeral, enc);
        CollectionAssert.AreEqual(vector.Key, context.Key);
        CollectionAssert.AreEqual(vector.BaseNonce, context.BaseNonce);
        CollectionAssert.AreEqual(vector.ExporterSecret, context.ExporterSecret);
        CollectionAssert.AreEqual(
            vector.Encryptions[0].Ciphertext, context.Seal(vector.Encryptions[0].Aad, Rfc9180Vector.Plaintext));
    }

    [TestMethod]
    public void SetupBaseR_AeadIdNotImplemented_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeBaseMode.SetupBaseR(
            vector.PublicKeyEphemeral, vector.PrivateKeyReceiver, vector.Info, (HpkeAead)2));
    }

    [TestMethod]
    public void SetupBaseS_AeadIdNotImplemented_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeBaseMode.SetupBaseS(
            vector.PublicKeyReceiver, vector.Info, (HpkeAead)2, vector.PrivateKeyEphemeral, out _));
    }

    [TestMethod]
    public void SetupBaseR_LowOrderEnc_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<CryptographicException>(() => HpkeBaseMode.SetupBaseR(
            new byte[HpkeBaseMode.KeySize], vector.PrivateKeyReceiver, vector.Info, vector.Aead));
    }

    [TestMethod]
    public void SetupBaseS_LowOrderReceiverKey_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<CryptographicException>(() => HpkeBaseMode.SetupBaseS(
            new byte[HpkeBaseMode.KeySize], vector.Info, vector.Aead, vector.PrivateKeyEphemeral, out _));
    }

    [TestMethod]
    public void SetupBaseR_ShortKey_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<ArgumentException>(() => HpkeBaseMode.SetupBaseR(
            vector.PublicKeyEphemeral, new byte[31], vector.Info, vector.Aead));
    }
}
