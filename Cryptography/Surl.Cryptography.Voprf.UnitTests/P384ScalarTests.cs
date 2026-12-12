using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class P384ScalarTests
{
    [TestMethod]
    public void TryDeserialize_WrongLength_IsRefused()
    {
        Assert.IsFalse(P384Scalar.TryDeserialize(new byte[47], out var scalar));
        Assert.AreEqual(BigInteger.Zero, scalar);
        Assert.IsFalse(P384Scalar.TryDeserialize(new byte[49], out _));
    }

    [TestMethod]
    public void TryDeserialize_Zero_IsAccepted()
    {
        Assert.IsTrue(P384Scalar.TryDeserialize(new byte[48], out var scalar));
        Assert.AreEqual(BigInteger.Zero, scalar);
    }

    [TestMethod]
    public void TryDeserialize_OrderAndAbove_IsRefused()
    {
        var order = P384Scalar.Serialize(P384Curve.GroupOrder);

        Assert.IsFalse(P384Scalar.TryDeserialize(order, out _));
        Assert.IsFalse(P384Scalar.TryDeserialize(Enumerable.Repeat((byte)0xFF, 48).ToArray(), out _));
    }

    [TestMethod]
    public void TryDeserialize_OrderMinusOne_IsAccepted()
    {
        var bytes = P384Scalar.Serialize(P384Curve.GroupOrder - 1);

        Assert.IsTrue(P384Scalar.TryDeserialize(bytes, out var scalar));
        Assert.AreEqual(P384Curve.GroupOrder - 1, scalar);
    }

    [TestMethod]
    public void TryDeserializeNonZero_ZeroIsRefusedAndOneIsAccepted()
    {
        Assert.IsFalse(P384Scalar.TryDeserializeNonZero(new byte[48], out _));
        Assert.IsFalse(P384Scalar.TryDeserializeNonZero(new byte[3], out _));
        Assert.IsTrue(P384Scalar.TryDeserializeNonZero(P384Scalar.Serialize(BigInteger.One), out var one));
        Assert.AreEqual(BigInteger.One, one);
    }

    [TestMethod]
    public void Serialize_SmallScalar_IsLeftPaddedTo48Bytes()
    {
        var bytes = P384Scalar.Serialize(258);

        Assert.HasCount(48, bytes);
        Assert.AreEqual((byte)1, bytes[46]);
        Assert.AreEqual((byte)2, bytes[47]);
        Assert.AreEqual((byte)0, bytes[0]);
    }

    [TestMethod]
    public void Reduce_NegativeAndLargeValues_LandInTheRange()
    {
        Assert.AreEqual(P384Curve.GroupOrder - 5, P384Scalar.Reduce(-5));
        Assert.AreEqual(BigInteger.Zero, P384Scalar.Reduce(P384Curve.GroupOrder * 3));
        Assert.AreEqual(new BigInteger(7), P384Scalar.Reduce(P384Curve.GroupOrder + 7));
    }

    [TestMethod]
    public void Invert_TimesTheScalar_IsOne()
    {
        var scalar = TestBytes.IntegerFromHex("504650f53df8f16f6861633388936ea23338fa65ec36e0290022b48eb562889d89dbfa691d1cde91517fa222ed7ad364");

        var product = P384Scalar.Reduce(scalar * P384Scalar.Invert(scalar));

        Assert.AreEqual(BigInteger.One, product);
    }

    [TestMethod]
    public void RandomNonZero_SkipsValuesAtOrAboveTheOrderAndZero()
    {
        var wanted = P384Scalar.Serialize(12345);
        var source = new ScriptedRandomByteSource(
            Enumerable.Repeat((byte)0xFF, 48).ToArray(),
            new byte[48],
            wanted);

        var scalar = P384Scalar.RandomNonZero(source);

        Assert.AreEqual(new BigInteger(12345), scalar);
        Assert.AreEqual(3, source.FillCount);
    }

    [TestMethod]
    public void RandomNonZero_SourceThatOnlyGivesZeros_ThrowsInsteadOfLooping()
    {
        var source = new ZeroRandomByteSource();

        Assert.ThrowsExactly<InvalidOperationException>(() => P384Scalar.RandomNonZero(source));
        Assert.AreEqual(P384Scalar.MaximumRandomAttempts, source.FillCount);
    }

    private sealed class ZeroRandomByteSource : IRandomByteSource
    {
        public int FillCount { get; private set; }

        public void Fill(Span<byte> destination)
        {
            FillCount++;
            destination.Clear();
        }
    }
}
