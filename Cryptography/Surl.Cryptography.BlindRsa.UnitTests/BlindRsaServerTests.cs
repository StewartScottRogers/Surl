using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class BlindRsaServerTests
{
    [TestMethod]
    public void BlindSign_BlindedMessageOfTheWrongLength_ThrowsUnexpectedInputSize()
    {
        var exception = Assert.ThrowsExactly<CryptographicException>(() => BlindRsaServer.BlindSign(RfcKey.PrivateKey, new byte[511]));

        Assert.AreEqual("unexpected input size", exception.Message);
    }

    [TestMethod]
    public void BlindSign_BlindedMessageNotBelowTheModulus_ThrowsOutOfRange()
    {
        var modulusBytes = ModularArithmetic.ToBytes(RfcKey.PublicKey.Modulus, 512);

        var exception = Assert.ThrowsExactly<CryptographicException>(() => BlindRsaServer.BlindSign(RfcKey.PrivateKey, modulusBytes));

        Assert.AreEqual("message representative out of range", exception.Message);
    }

    [TestMethod]
    public void BlindSign_FaultInTheCrtPath_IsRefusedInsteadOfReturned()
    {
        Assert.IsTrue(ModularArithmetic.TryInvert(RfcKey.PublicExponent, RfcKey.PrimeP - 1, out var exponentModP));
        Assert.IsTrue(ModularArithmetic.TryInvert(RfcKey.PublicExponent, RfcKey.PrimeQ - 1, out var exponentModQ));
        Assert.IsTrue(ModularArithmetic.TryInvert(RfcKey.PrimeQ % RfcKey.PrimeP, RfcKey.PrimeP, out var inverseOfQ));
        var faulty = new BlindRsaPrivateKey(RfcKey.PublicKey, RfcKey.PrimeP, RfcKey.PrimeQ, exponentModP + 2, exponentModQ, inverseOfQ);
        var blinded = Rfc9474Vector.All[2].BlindedMessage;

        var exception = Assert.ThrowsExactly<CryptographicException>(() => BlindRsaServer.BlindSign(faulty, blinded));

        Assert.AreEqual("signing failure", exception.Message);
    }

    [TestMethod]
    public void BlindSign_ZeroMessage_SignsToZero()
    {
        var signature = BlindRsaServer.BlindSign(RfcKey.PrivateKey, new byte[512]);

        CollectionAssert.AreEqual(new byte[512], signature);
        Assert.AreEqual(BigInteger.Zero, RfcKey.ToInteger(signature));
    }
}
