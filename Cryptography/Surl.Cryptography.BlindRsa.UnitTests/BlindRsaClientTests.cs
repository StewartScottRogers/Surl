using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class BlindRsaClientTests
{
    private static readonly byte[] Message = [1, 2, 3, 4, 5];

    [TestMethod]
    public void Prepare_IdentityVariant_ReturnsTheMessageAndReadsNoRandomness()
    {
        var random = new ScriptedRandomByteSource();

        var prepared = BlindRsaClient.Prepare(BlindRsaVariant.Sha384PssDeterministic, Message, random);

        CollectionAssert.AreEqual(Message, prepared);
    }

    [TestMethod]
    public void Prepare_RandomizedVariant_PutsThirtyTwoRandomBytesFirst()
    {
        var prefix = Enumerable.Range(100, 32).Select(value => (byte)value).ToArray();

        var prepared = BlindRsaClient.Prepare(BlindRsaVariant.Sha384PssRandomized, Message, new ScriptedRandomByteSource(prefix));

        CollectionAssert.AreEqual(prefix.Concat(Message).ToArray(), prepared);
    }

    [TestMethod]
    public void Blind_RandomSource_RejectsUnusableBlindingFactorsAndMatchesTheChosenValuesForm()
    {
        var variant = BlindRsaVariant.Sha384PssDeterministic;
        var publicKey = RfcKey.PublicKey;
        var length = publicKey.ModulusLength;
        var salt = Enumerable.Repeat((byte)7, 48).ToArray();
        var goodFactor = new SeededRandomByteSource([9]);
        var factorBytes = new byte[length];
        goodFactor.Fill(factorBytes);
        factorBytes[0] &= 0x7f;
        var random = new ScriptedRandomByteSource(
            salt,
            new byte[length],
            ToBytes(publicKey.Modulus, length),
            ToBytes(RfcKey.PrimeP, length),
            factorBytes);

        var result = BlindRsaClient.Blind(variant, publicKey, Message, random);

        Assert.AreEqual(5, random.FillCount);
        var factor = RfcKey.ToInteger(factorBytes);
        Assert.AreEqual(factor * result.BlindingInverse % publicKey.Modulus, BigInteger.One);
        var expected = BlindRsaClient.Blind(variant, publicKey, Message, salt, result.BlindingInverse);
        CollectionAssert.AreEqual(expected.BlindedMessage, result.BlindedMessage);
    }

    [TestMethod]
    public void Blind_ChosenSaltOfTheWrongLength_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            BlindRsaClient.Blind(BlindRsaVariant.Sha384PssDeterministic, RfcKey.PublicKey, Message, new byte[47], BigInteger.One));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Blind_InverseOutOfRange_Throws(int inverse)
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            BlindRsaClient.Blind(BlindRsaVariant.Sha384PssZeroDeterministic, RfcKey.PublicKey, Message, [], inverse));
    }

    [TestMethod]
    public void Blind_InverseSharingAFactorWithTheModulus_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            BlindRsaClient.Blind(BlindRsaVariant.Sha384PssZeroDeterministic, RfcKey.PublicKey, Message, [], RfcKey.PrimeP));
    }

    [TestMethod]
    public void BlindEncoded_MessageSharingAFactorWithTheModulus_ThrowsInvalidInput()
    {
        var exception = Assert.ThrowsExactly<CryptographicException>(() =>
            BlindRsaClient.BlindEncoded(RfcKey.PublicKey, RfcKey.PrimeQ, 3, 3));

        Assert.AreEqual("invalid input", exception.Message);
    }

    [TestMethod]
    public void Finalize_BlindSignatureOfTheWrongLength_ThrowsUnexpectedInputSize()
    {
        var exception = Assert.ThrowsExactly<CryptographicException>(() =>
            BlindRsaClient.Finalize(BlindRsaVariant.Sha384PssDeterministic, RfcKey.PublicKey, Message, new byte[511], 3));

        Assert.AreEqual("unexpected input size", exception.Message);
    }

    [TestMethod]
    public void Finalize_SignatureOfAnotherMessage_ThrowsInvalidSignature()
    {
        var vector = Rfc9474Vector.All[2];

        var exception = Assert.ThrowsExactly<CryptographicException>(() =>
            BlindRsaClient.Finalize(BlindRsaVariant.Sha384PssDeterministic, RfcKey.PublicKey, Message, vector.BlindSignature, RfcKey.ToInteger(vector.BlindingInverse)));

        Assert.AreEqual("invalid signature", exception.Message);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void WholeProtocol_SeededRandomness_ProducesASignatureThatVerifiesAndABlindedMessageThatRepeats(int vectorIndex)
    {
        var variant = RfcKey.VariantOf(vectorIndex);

        var first = RunProtocol(variant, [4, 2]);
        var second = RunProtocol(variant, [4, 2]);
        var other = RunProtocol(variant, [4, 3]);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreNotEqual(first, other);
    }

    private static byte[] RunProtocol(BlindRsaVariant variant, byte[] seed)
    {
        var random = new SeededRandomByteSource(seed);
        var prepared = BlindRsaClient.Prepare(variant, Message, random);
        var blinding = BlindRsaClient.Blind(variant, RfcKey.PublicKey, prepared, random);
        var blindSignature = BlindRsaServer.BlindSign(RfcKey.PrivateKey, blinding.BlindedMessage);
        var signature = BlindRsaClient.Finalize(variant, RfcKey.PublicKey, prepared, blindSignature, blinding.BlindingInverse);
        Assert.IsTrue(BlindRsaVerifier.Verify(variant, RfcKey.PublicKey, prepared, signature));
        return blinding.BlindedMessage;
    }

    private static byte[] ToBytes(BigInteger value, int length) => ModularArithmetic.ToBytes(value, length);
}
