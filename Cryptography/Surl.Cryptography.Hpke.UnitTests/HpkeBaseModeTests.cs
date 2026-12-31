using System.Security.Cryptography;

namespace Surl.Cryptography.Hpke;

[TestClass]
public sealed class HpkeBaseModeTests
{
    public static IEnumerable<Rfc9180Vector> Vectors => Rfc9180Vector.All;

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void SetupBaseR_RfcVector_ReproducesKeyScheduleOutputs(Rfc9180Vector vector)
    {
        HpkeKeyPair receiver = new(vector.Kem, vector.PrivateKeyReceiver);

        HpkeContext context = HpkeBaseMode.SetupBaseR(
            receiver, vector.Kdf, vector.Aead, vector.PublicKeyEphemeral, vector.Info);

        CollectionAssert.AreEqual(vector.Key, context.Key);
        CollectionAssert.AreEqual(vector.BaseNonce, context.BaseNonce);
        CollectionAssert.AreEqual(vector.ExporterSecret, context.ExporterSecret);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void SetupBaseS_RfcVector_ReproducesEncAndKeyScheduleOutputs(Rfc9180Vector vector)
    {
        HpkeContext context = HpkeBaseMode.SetupBaseS(
            vector.Suite, vector.PublicKeyReceiver, vector.Info, vector.PrivateKeyEphemeral, out byte[] enc);

        CollectionAssert.AreEqual(vector.PublicKeyEphemeral, enc);
        CollectionAssert.AreEqual(vector.Key, context.Key);
        CollectionAssert.AreEqual(vector.BaseNonce, context.BaseNonce);
        CollectionAssert.AreEqual(vector.ExporterSecret, context.ExporterSecret);
        CollectionAssert.AreEqual(
            vector.Encryptions[0].Ciphertext, context.Seal(vector.Encryptions[0].Aad, Rfc9180Vector.Plaintext));
    }

    [TestMethod]
    [DataRow("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a", "8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a")]
    [DataRow("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb", "de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f")]
    public void ComputePublicKey_Rfc7748Vector_DerivesThePublicKey(string privateKeyHex, string publicKeyHex)
    {
        CollectionAssert.AreEqual(Convert.FromHexString(publicKeyHex), HpkeBaseMode.ComputePublicKey(Convert.FromHexString(privateKeyHex)));
    }

    [TestMethod]
    public void ComputePublicKey_Rfc9180ReceiverKey_DerivesItsPublicKey()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        CollectionAssert.AreEqual(vector.PublicKeyReceiver, HpkeBaseMode.ComputePublicKey(vector.PrivateKeyReceiver));
    }

    [TestMethod]
    public void ComputePublicKey_KeyOfTheWrongLength_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => HpkeBaseMode.ComputePublicKey(new byte[31]));
    }

    [TestMethod]
    public void SetupBaseR_AeadIdNotImplemented_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeBaseMode.SetupBaseR(
            vector.PublicKeyEphemeral, vector.PrivateKeyReceiver, vector.Info, (HpkeAead)4));
    }

    [TestMethod]
    public void SetupBaseS_AeadIdNotImplemented_Throws()
    {
        Rfc9180Vector vector = Rfc9180Vector.A11;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HpkeBaseMode.SetupBaseS(
            vector.PublicKeyReceiver, vector.Info, (HpkeAead)4, vector.PrivateKeyEphemeral, out _));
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
