using System.Security.Cryptography;

namespace Surl.Jose.UnitTests;

[TestClass]
public sealed class P256PublicPointTests
{
    [TestMethod]
    public void Compute_Rfc7515A3PrivateScalar_GivesThePublishedPoint()
    {
        var point = P256PublicPoint.Compute(TestKeys.Decode(Rfc7515Examples.EcD));

        Assert.AreEqual(Rfc7515Examples.EcX, Base64Url.Encode(point.X!));
        Assert.AreEqual(Rfc7515Examples.EcY, Base64Url.Encode(point.Y!));
    }

    [TestMethod]
    public void Compute_One_IsTheGenerator()
    {
        var point = P256PublicPoint.Compute([1]);

        Assert.AreEqual("6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296", Convert.ToHexString(point.X!));
        Assert.AreEqual("4FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5", Convert.ToHexString(point.Y!));
    }

    [TestMethod]
    public void Compute_Two_IsTheDoubledGenerator()
    {
        var point = P256PublicPoint.Compute([2]);

        Assert.AreEqual("7CF27B188D034F7E8A52380304B51AC3C08969E277F21B35A60B48FC47669978", Convert.ToHexString(point.X!));
    }

    [TestMethod]
    public void Compute_ScalarsOfFreshBclKeys_GiveTheirPublicPoints()
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var exported = key.ExportParameters(true);

            var point = P256PublicPoint.Compute(exported.D!);

            CollectionAssert.AreEqual(exported.Q.X, point.X);
            CollectionAssert.AreEqual(exported.Q.Y, point.Y);
        }
    }

    [TestMethod]
    public void Compute_ScalarOrderMinusOne_IsTheNegatedGenerator()
    {
        var orderMinusOne = Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632550");

        var point = P256PublicPoint.Compute(orderMinusOne);

        Assert.AreEqual("6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296", Convert.ToHexString(point.X!));
        Assert.AreEqual("B01CBD1C01E58065711814B583F061E9D431CCA994CEA1313449BF97C840AE0A", Convert.ToHexString(point.Y!));
    }

    [TestMethod]
    public void Compute_ScalarZeroOrNotBelowTheOrder_ThrowsArgumentOutOfRangeException()
    {
        var order = Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => P256PublicPoint.Compute([]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => P256PublicPoint.Compute([0]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => P256PublicPoint.Compute(order));
    }

    [TestMethod]
    public void IsOnCurve_TheRfc7515A3Point_IsTrue()
    {
        Assert.IsTrue(P256PublicPoint.IsOnCurve(TestKeys.Decode(Rfc7515Examples.EcX), TestKeys.Decode(Rfc7515Examples.EcY)));
    }

    [TestMethod]
    public void IsOnCurve_PointOffTheCurveOrCoordinateNotBelowThePrime_IsFalse()
    {
        var x = TestKeys.Decode(Rfc7515Examples.EcX);
        var y = TestKeys.Decode(Rfc7515Examples.EcY);
        var tooBig = Enumerable.Repeat((byte)0xFF, 32).ToArray();

        Assert.IsFalse(P256PublicPoint.IsOnCurve(x, x));
        Assert.IsFalse(P256PublicPoint.IsOnCurve(tooBig, y));
        Assert.IsFalse(P256PublicPoint.IsOnCurve(x, tooBig));
    }
}
