using System.Numerics;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class Rfc9474VectorTests
{
    [TestMethod]
    public void Key_FromThePrimes_HasTheAppendixModulusAndExponent()
    {
        Assert.AreEqual(RfcKey.ToInteger(Rfc9474Vector.Modulus), RfcKey.PublicKey.Modulus);
        Assert.AreEqual(new BigInteger(65537), RfcKey.PublicKey.Exponent);
        Assert.AreEqual(4096, RfcKey.PublicKey.ModulusBits);
        Assert.AreEqual(512, RfcKey.PublicKey.ModulusLength);
    }

    [TestMethod]
    public void ApplyPrivateExponent_CrtForm_EqualsTheAppendixPrivateExponent()
    {
        var message = new BigInteger(123456789);

        var crt = RfcKey.PrivateKey.ApplyPrivateExponent(message);

        Assert.AreEqual(BigInteger.ModPow(message, RfcKey.ToInteger(Rfc9474Vector.PrivateExponent), RfcKey.PublicKey.Modulus), crt);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Prepare_ScriptedPrefix_GivesTheVectorsPreparedMessage(int vectorIndex)
    {
        var vector = Rfc9474Vector.All[vectorIndex];
        var random = new ScriptedRandomByteSource(vector.MessagePrefix.Length == 0 ? [] : [vector.MessagePrefix]);

        var prepared = BlindRsaClient.Prepare(RfcKey.VariantOf(vectorIndex), Rfc9474Vector.Message, random);

        CollectionAssert.AreEqual(vector.PreparedMessage, prepared, vector.Name);
        Assert.AreEqual(vector.MessagePrefix.Length == 0 ? 0 : 1, random.FillCount, vector.Name);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Encode_VectorsSalt_GivesTheVectorsEncodedMessage(int vectorIndex)
    {
        var vector = Rfc9474Vector.All[vectorIndex];

        var encoded = PssEncoding.Encode(vector.PreparedMessage, RfcKey.PublicKey.ModulusBits - 1, vector.Salt);

        CollectionAssert.AreEqual(vector.EncodedMessage, encoded, vector.Name);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Blind_VectorsSaltAndInverse_GivesTheVectorsBlindedMessage(int vectorIndex)
    {
        var vector = Rfc9474Vector.All[vectorIndex];

        var result = BlindRsaClient.Blind(
            RfcKey.VariantOf(vectorIndex), RfcKey.PublicKey, vector.PreparedMessage, vector.Salt, RfcKey.ToInteger(vector.BlindingInverse));

        CollectionAssert.AreEqual(vector.BlindedMessage, result.BlindedMessage, vector.Name);
        Assert.AreEqual(RfcKey.ToInteger(vector.BlindingInverse), result.BlindingInverse);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void BlindSign_VectorsBlindedMessage_GivesTheVectorsBlindSignature(int vectorIndex)
    {
        var vector = Rfc9474Vector.All[vectorIndex];

        var blindSignature = BlindRsaServer.BlindSign(RfcKey.PrivateKey, vector.BlindedMessage);

        CollectionAssert.AreEqual(vector.BlindSignature, blindSignature, vector.Name);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Finalize_VectorsBlindSignature_GivesTheVectorsSignature(int vectorIndex)
    {
        var vector = Rfc9474Vector.All[vectorIndex];

        var signature = BlindRsaClient.Finalize(
            RfcKey.VariantOf(vectorIndex), RfcKey.PublicKey, vector.PreparedMessage, vector.BlindSignature, RfcKey.ToInteger(vector.BlindingInverse));

        CollectionAssert.AreEqual(vector.Signature, signature, vector.Name);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Verify_VectorsSignature_IsAcceptedAndAChangedMessageOrSignatureIsRefused(int vectorIndex)
    {
        var vector = Rfc9474Vector.All[vectorIndex];
        var variant = RfcKey.VariantOf(vectorIndex);
        var changedMessage = (byte[])vector.PreparedMessage.Clone();
        changedMessage[^1] ^= 0x01;
        var changedSignature = (byte[])vector.Signature.Clone();
        changedSignature[^1] ^= 0x01;

        Assert.IsTrue(BlindRsaVerifier.Verify(variant, RfcKey.PublicKey, vector.PreparedMessage, vector.Signature), vector.Name);
        Assert.IsFalse(BlindRsaVerifier.Verify(variant, RfcKey.PublicKey, changedMessage, vector.Signature), vector.Name);
        Assert.IsFalse(BlindRsaVerifier.Verify(variant, RfcKey.PublicKey, vector.PreparedMessage, changedSignature), vector.Name);
    }
}
