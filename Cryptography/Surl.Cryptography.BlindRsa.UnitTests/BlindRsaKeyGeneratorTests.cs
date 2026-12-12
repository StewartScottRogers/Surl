using System.Numerics;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class BlindRsaKeyGeneratorTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(97)]
    [DataRow(101)]
    [DataRow(7919)]
    [DataRow(2147483647)]
    public void IsProbablePrime_Prime_IsTrue(int value)
    {
        Assert.AreEqual(value > 1, BlindRsaKeyGenerator.IsProbablePrime(value));
    }

    [TestMethod]
    public void IsProbablePrime_MersennePrimeOfOneHundredTwentySevenBits_IsTrue()
    {
        Assert.IsTrue(BlindRsaKeyGenerator.IsProbablePrime((BigInteger.One << 127) - 1));
    }

    [TestMethod]
    public void IsProbablePrime_RfcPrimes_AreTrueAndTheirProductIsNot()
    {
        Assert.IsTrue(BlindRsaKeyGenerator.IsProbablePrime(RfcKey.PrimeP));
        Assert.IsTrue(BlindRsaKeyGenerator.IsProbablePrime(RfcKey.PrimeQ));
        Assert.IsFalse(BlindRsaKeyGenerator.IsProbablePrime(RfcKey.PrimeP * RfcKey.PrimeQ));
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(10403)]
    [DataRow(3215031751)]
    [DataRow(1122004669633)]
    public void IsProbablePrime_Composite_IsFalse(long value)
    {
        Assert.IsFalse(BlindRsaKeyGenerator.IsProbablePrime(value));
    }

    [TestMethod]
    public void IsSuitablePrime_PrimeWhoseMinusOneHasTheExponentAsAFactor_IsFalse()
    {
        var unsuitable = Enumerable.Range(2, 400).Select(factor => (65537 * new BigInteger(factor)) + 1)
            .First(BlindRsaKeyGenerator.IsProbablePrime);

        Assert.IsFalse(BlindRsaKeyGenerator.IsSuitablePrime(unsuitable));
        Assert.IsTrue(BlindRsaKeyGenerator.IsSuitablePrime(RfcKey.PrimeP));
    }

    [TestMethod]
    [DataRow(1008)]
    [DataRow(1030)]
    public void Generate_UnusableModulusLength_Throws(int modulusBits)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BlindRsaKeyGenerator.Generate(new SeededRandomByteSource([1]), modulusBits));
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void Generate_SameSeedBytes_GiveTheSameKeyAndADifferentSeedAnotherOne()
    {
        var first = BlindRsaKeyGenerator.Generate(new SeededRandomByteSource([1, 2, 3]));
        var again = BlindRsaKeyGenerator.Generate(new SeededRandomByteSource([1, 2, 3]));
        var other = BlindRsaKeyGenerator.Generate(new SeededRandomByteSource([1, 2, 4]));

        Assert.AreEqual(first.PublicKey.Modulus, again.PublicKey.Modulus);
        Assert.AreNotEqual(first.PublicKey.Modulus, other.PublicKey.Modulus);
        Assert.AreEqual(2048, first.PublicKey.ModulusBits);
        Assert.AreEqual(new BigInteger(65537), first.PublicKey.Exponent);
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void Generate_Key_SignsThroughTheWholeProtocolAndVerifies()
    {
        var key = BlindRsaKeyGenerator.Generate(new SeededRandomByteSource([7]));
        var variant = BlindRsaVariant.Sha384PssDeterministic;
        var random = new SeededRandomByteSource([8]);
        var prepared = BlindRsaClient.Prepare(variant, [1, 2, 3], random);

        var blinding = BlindRsaClient.Blind(variant, key.PublicKey, prepared, random);
        var blindSignature = BlindRsaServer.BlindSign(key, blinding.BlindedMessage);
        var signature = BlindRsaClient.Finalize(variant, key.PublicKey, prepared, blindSignature, blinding.BlindingInverse);

        Assert.IsTrue(BlindRsaVerifier.Verify(variant, key.PublicKey, prepared, signature));
        Assert.HasCount(256, signature);
    }
}
