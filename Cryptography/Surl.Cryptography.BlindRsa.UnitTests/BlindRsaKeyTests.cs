using System.Numerics;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class BlindRsaKeyTests
{
    [TestMethod]
    [DataRow(1023, 65537, DisplayName = "modulus under 1024 bits")]
    [DataRow(1024, 2, DisplayName = "exponent under 3")]
    [DataRow(1024, 65538, DisplayName = "even exponent")]
    public void PublicKey_Unusable_Throws(int modulusBits, int exponent)
    {
        var modulus = (BigInteger.One << (modulusBits - 1)) + 1;

        Assert.ThrowsExactly<ArgumentException>(() => new BlindRsaPublicKey(modulus, exponent));
    }

    [TestMethod]
    public void PublicKey_EvenModulus_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new BlindRsaPublicKey(BigInteger.One << 1100, 65537));
    }

    [TestMethod]
    public void PublicKey_OddModulusOfOneThousandAndTwentyFiveBits_HasOneHundredTwentyNineBytes()
    {
        var key = new BlindRsaPublicKey((BigInteger.One << 1024) + 1, 3);

        Assert.AreEqual(1025, key.ModulusBits);
        Assert.AreEqual(129, key.ModulusLength);
    }

    [TestMethod]
    public void FromPrimes_ExponentSharingAFactorWithPMinusOne_Throws()
    {
        var exponent = OddPart(RfcKey.PrimeP - 1);

        Assert.ThrowsExactly<ArgumentException>(() => BlindRsaPrivateKey.FromPrimes(RfcKey.PrimeP, RfcKey.PrimeQ, exponent));
    }

    [TestMethod]
    public void FromPrimes_ExponentSharingAFactorOnlyWithQMinusOne_Throws()
    {
        var factor = OddPart(RfcKey.PrimeQ - 1);
        while (!BigInteger.GreatestCommonDivisor(factor, RfcKey.PrimeP - 1).IsOne)
        {
            factor /= BigInteger.GreatestCommonDivisor(factor, RfcKey.PrimeP - 1);
        }

        Assert.IsGreaterThan(BigInteger.One, factor);

        Assert.ThrowsExactly<ArgumentException>(() => BlindRsaPrivateKey.FromPrimes(RfcKey.PrimeP, RfcKey.PrimeQ, factor));
    }

    [TestMethod]
    public void FromPrimes_EqualPrimes_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => BlindRsaPrivateKey.FromPrimes(RfcKey.PrimeP, RfcKey.PrimeP, 65537));
    }

    [TestMethod]
    public void FromPrimes_SmallerPrimeFirst_SignsLikeTheLargerFirst()
    {
        var swapped = BlindRsaPrivateKey.FromPrimes(RfcKey.PrimeQ, RfcKey.PrimeP, 65537);

        Assert.AreEqual(RfcKey.PrivateKey.ApplyPrivateExponent(1234567), swapped.ApplyPrivateExponent(1234567));
    }

    private static BigInteger OddPart(BigInteger value)
    {
        while (value.IsEven)
        {
            value >>= 1;
        }

        return value;
    }
}
