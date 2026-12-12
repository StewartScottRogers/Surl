using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class P384CurveTests
{
    [TestMethod]
    public void FieldPrime_IsTheNistP384Prime()
    {
        var expected = TestBytes.IntegerFromHex(
            "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEFFFFFFFF0000000000000000FFFFFFFF");

        Assert.AreEqual(expected, P384Curve.FieldPrime);
    }

    [TestMethod]
    public void CoefficientA_IsMinusThree()
    {
        Assert.AreEqual(P384Curve.FieldPrime - 3, P384Curve.CoefficientA);
    }

    [TestMethod]
    public void Generator_IsOnTheCurve()
    {
        Assert.IsTrue(P384Point.Generator.IsOnCurve());
    }

    [TestMethod]
    public void GroupOrder_TimesTheGenerator_IsTheIdentity()
    {
        var product = P384Point.Generator.Multiply(P384Curve.GroupOrder);

        Assert.IsTrue(product.IsIdentity);
    }

    [TestMethod]
    public void GroupOrderPlusOne_TimesTheGenerator_IsTheGenerator()
    {
        var product = P384Point.Generator.Multiply(P384Curve.GroupOrder + BigInteger.One);

        CollectionAssert.AreEqual(P384Point.Generator.Serialize(), product.Serialize());
    }

    [TestMethod]
    public void GroupOrder_IsPrimeAndMatchesRfc9497()
    {
        var rfc9497Order = TestBytes.IntegerFromHex(
            "fffffffffffffffffffffffffffffffffffffffffffffff" +
            "fc7634d81f4372ddf581a0db248b0a77aecec196accc52973");

        Assert.AreEqual(rfc9497Order, P384Curve.GroupOrder);
        Assert.AreEqual(BigInteger.One, BigInteger.ModPow(2, P384Curve.GroupOrder - 1, P384Curve.GroupOrder));
    }
}
