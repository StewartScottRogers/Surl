using System.Numerics;

namespace Surl.Cryptography.BlindRsa.UnitTests;

[TestClass]
public sealed class ModularArithmeticTests
{
    [TestMethod]
    [DataRow(0, 7)]
    [DataRow(7, 7)]
    [DataRow(8, 7)]
    [DataRow(-3, 7)]
    [DataRow(6, 9)]
    public void TryInvert_NoInverse_IsFalse(int value, int modulus)
    {
        Assert.IsFalse(ModularArithmetic.TryInvert(value, modulus, out var inverse));
        Assert.AreEqual(BigInteger.Zero, inverse);
    }

    [TestMethod]
    [DataRow(3, 7, 5)]
    [DataRow(1, 7, 1)]
    [DataRow(2, 9, 5)]
    public void TryInvert_Coprime_GivesTheInverse(int value, int modulus, int expected)
    {
        Assert.IsTrue(ModularArithmetic.TryInvert(value, modulus, out var inverse));
        Assert.AreEqual(new BigInteger(expected), inverse);
    }

    [TestMethod]
    public void ToBytes_SmallValue_IsLeftPaddedWithZeros()
    {
        CollectionAssert.AreEqual(new byte[] { 0, 0, 1, 2 }, ModularArithmetic.ToBytes(0x0102, 4));
        CollectionAssert.AreEqual(new byte[] { 0, 0 }, ModularArithmetic.ToBytes(0, 2));
    }

    [TestMethod]
    public void ToInteger_BigEndianBytes_IsUnsigned()
    {
        Assert.AreEqual(new BigInteger(0xff02), ModularArithmetic.ToInteger([0xff, 0x02]));
    }
}
