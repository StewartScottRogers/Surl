namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class BlindRsaVerifierTests
{
    [TestMethod]
    public void Verify_SignatureOfTheWrongLength_IsFalse()
    {
        var vector = Rfc9474Vector.All[2];

        Assert.IsFalse(BlindRsaVerifier.Verify(BlindRsaVariant.Sha384PssDeterministic, RfcKey.PublicKey, vector.PreparedMessage, vector.Signature[1..]));
    }

    [TestMethod]
    public void Verify_SignatureNotBelowTheModulus_IsFalse()
    {
        var modulusBytes = ModularArithmetic.ToBytes(RfcKey.PublicKey.Modulus, 512);

        Assert.IsFalse(BlindRsaVerifier.Verify(BlindRsaVariant.Sha384PssDeterministic, RfcKey.PublicKey, [1], modulusBytes));
    }

    [TestMethod]
    public void Verify_VariantOfAnotherSaltLength_IsFalse()
    {
        var vector = Rfc9474Vector.All[2];

        Assert.IsFalse(BlindRsaVerifier.Verify(BlindRsaVariant.Sha384PssZeroDeterministic, RfcKey.PublicKey, vector.PreparedMessage, vector.Signature));
    }
}
