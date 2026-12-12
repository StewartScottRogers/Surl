using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class P384PointTests
{
    private static readonly P384Point G = P384Point.Generator;

    [TestMethod]
    public void Add_PointToItself_EqualsDoubling()
    {
        var sum = G.Add(G);

        CollectionAssert.AreEqual(G.Multiply(2).Serialize(), sum.Serialize());
        Assert.IsTrue(sum.IsOnCurve());
    }

    [TestMethod]
    public void Add_PointAndItsNegation_IsTheIdentity()
    {
        var sum = G.Add(G.Negate());

        Assert.IsTrue(sum.IsIdentity);
    }

    [TestMethod]
    public void Add_IdentityOnEitherSide_ReturnsTheOtherPoint()
    {
        CollectionAssert.AreEqual(G.Serialize(), P384Point.Identity.Add(G).Serialize());
        CollectionAssert.AreEqual(G.Serialize(), G.Add(P384Point.Identity).Serialize());
    }

    [TestMethod]
    public void Add_DistinctPoints_IsAssociativeAndStaysOnTheCurve()
    {
        var two = G.Multiply(2);
        var three = G.Multiply(3);
        var five = G.Multiply(5);

        var sum = two.Add(three);
        var otherOrder = three.Add(two);

        CollectionAssert.AreEqual(five.Serialize(), sum.Serialize());
        CollectionAssert.AreEqual(five.Serialize(), otherOrder.Serialize());
        Assert.IsTrue(five.IsOnCurve());
    }

    [TestMethod]
    public void Multiply_ByZero_IsTheIdentity()
    {
        Assert.IsTrue(G.Multiply(BigInteger.Zero).IsIdentity);
    }

    [TestMethod]
    public void Multiply_ByOne_IsTheSamePoint()
    {
        CollectionAssert.AreEqual(G.Serialize(), G.Multiply(BigInteger.One).Serialize());
    }

    [TestMethod]
    public void Multiply_TheIdentity_IsTheIdentity()
    {
        Assert.IsTrue(P384Point.Identity.Multiply(12345).IsIdentity);
    }

    [TestMethod]
    public void Negate_Identity_IsTheIdentity()
    {
        Assert.IsTrue(P384Point.Identity.Negate().IsIdentity);
    }

    [TestMethod]
    public void IsOnCurve_Identity_IsTrue()
    {
        Assert.IsTrue(P384Point.Identity.IsOnCurve());
    }

    [TestMethod]
    public void IsOnCurve_MovedCoordinate_IsFalse()
    {
        var moved = P384Point.FromCoordinates(G.X, G.Y + 1);

        Assert.IsFalse(moved.IsOnCurve());
    }

    [TestMethod]
    public void Serialize_Identity_IsOneZeroByte()
    {
        CollectionAssert.AreEqual(new byte[] { 0 }, P384Point.Identity.Serialize());
    }

    [TestMethod]
    public void Serialize_Generator_IsTheSec1CompressedEncoding()
    {
        var encoded = G.Serialize();

        Assert.HasCount(49, encoded);
        Assert.AreEqual((byte)(P384Field.IsOdd(P384Curve.GeneratorY) ? 3 : 2), encoded[0]);
        CollectionAssert.AreEqual(TestBytes.FromHex(Convert.ToHexString(P384Curve.GeneratorX.ToByteArray(isUnsigned: true, isBigEndian: true))), encoded[1..]);
    }

    [TestMethod]
    public void Deserialize_BothParities_RoundTrip()
    {
        var even = FindPoint(isOdd: false);
        var odd = FindPoint(isOdd: true);

        foreach (var point in new[] { even, odd })
        {
            Assert.IsTrue(P384Point.TryDeserialize(point.Serialize(), out var read));
            Assert.AreEqual(point.X, read.X);
            Assert.AreEqual(point.Y, read.Y);
        }
    }

    [TestMethod]
    public void Deserialize_WrongLength_IsRefused()
    {
        Assert.IsFalse(P384Point.TryDeserialize(new byte[48], out var point));
        Assert.IsNull(point);
        Assert.IsFalse(P384Point.TryDeserialize(new byte[50], out _));
        Assert.IsFalse(P384Point.TryDeserialize([0], out _));
    }

    [TestMethod]
    public void Deserialize_WrongPrefix_IsRefused()
    {
        foreach (byte prefix in new byte[] { 0, 1, 4 })
        {
            var encoded = G.Serialize();
            encoded[0] = prefix;

            Assert.IsFalse(P384Point.TryDeserialize(encoded, out _), $"prefix {prefix}");
        }
    }

    [TestMethod]
    public void Deserialize_XNotBelowTheFieldPrime_IsRefused()
    {
        var encoded = new byte[49];
        encoded[0] = 2;
        Array.Fill(encoded, (byte)0xFF, 1, 48);

        Assert.IsFalse(P384Point.TryDeserialize(encoded, out _));
    }

    [TestMethod]
    public void Deserialize_XWithNoPointOnTheCurve_IsRefused()
    {
        var encoded = new byte[49];
        encoded[0] = 2;
        IntegerEncoding.WriteBigEndian(FindXWithoutPoint(), encoded.AsSpan(1));

        Assert.IsFalse(P384Point.TryDeserialize(encoded, out _));
    }

    internal static BigInteger FindXWithoutPoint()
    {
        for (var x = new BigInteger(1); ; x++)
        {
            if (!P384Field.TrySquareRoot(P384Field.CurveEquation(x), out _))
            {
                return x;
            }
        }
    }

    private static P384Point FindPoint(bool isOdd)
    {
        for (var scalar = 2; ; scalar++)
        {
            var point = G.Multiply(scalar);
            if (P384Field.IsOdd(point.Y) == isOdd)
            {
                return point;
            }
        }
    }
}
