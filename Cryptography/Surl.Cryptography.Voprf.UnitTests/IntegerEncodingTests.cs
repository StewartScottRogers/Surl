using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class IntegerEncodingTests
{
    [TestMethod]
    public void ToFixedLength_SmallValue_IsLeftPaddedWithZeros()
    {
        var bytes = IntegerEncoding.ToFixedLength(new BigInteger(0x0102), 5);

        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 1, 2 }, bytes);
    }

    [TestMethod]
    public void ToFixedLength_Zero_IsAllZeros()
    {
        CollectionAssert.AreEqual(new byte[3], IntegerEncoding.ToFixedLength(BigInteger.Zero, 3));
    }

    [TestMethod]
    public void WriteBigEndian_ValueTooLong_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IntegerEncoding.ToFixedLength(new BigInteger(0x010000), 2));
    }

    [TestMethod]
    public void ReadBigEndian_IsUnsigned()
    {
        Assert.AreEqual(new BigInteger(0xFF01), IntegerEncoding.ReadBigEndian([0xFF, 0x01]));
    }
}
