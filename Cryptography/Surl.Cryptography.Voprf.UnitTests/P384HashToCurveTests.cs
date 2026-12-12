using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class P384HashToCurveTests
{
    [TestMethod]
    public void HashToCurve_EveryRfc9380J21Vector_ReproducesP()
    {
        Assert.HasCount(5, Rfc9380P384Vectors.All);
        var tag = TestBytes.Ascii(Rfc9380P384Vectors.DomainSeparationTag);

        foreach (var vector in Rfc9380P384Vectors.All)
        {
            var point = P384HashToCurve.HashToCurve(TestBytes.Ascii(vector.Message), tag);

            Assert.AreEqual(TestBytes.IntegerFromHex(vector.PX), point.X, $"P.x of '{vector.Message}'");
            Assert.AreEqual(TestBytes.IntegerFromHex(vector.PY), point.Y, $"P.y of '{vector.Message}'");
            Assert.IsTrue(point.IsOnCurve());
        }
    }

    [TestMethod]
    public void MapToCurve_EveryRfc9380J21FieldElement_ReproducesQ()
    {
        foreach (var vector in Rfc9380P384Vectors.All)
        {
            var first = P384HashToCurve.MapToCurve(TestBytes.IntegerFromHex(vector.U0));
            var second = P384HashToCurve.MapToCurve(TestBytes.IntegerFromHex(vector.U1));

            Assert.AreEqual(TestBytes.IntegerFromHex(vector.Q0X), first.X, $"Q0.x of '{vector.Message}'");
            Assert.AreEqual(TestBytes.IntegerFromHex(vector.Q0Y), first.Y, $"Q0.y of '{vector.Message}'");
            Assert.AreEqual(TestBytes.IntegerFromHex(vector.Q1X), second.X, $"Q1.x of '{vector.Message}'");
            Assert.AreEqual(TestBytes.IntegerFromHex(vector.Q1Y), second.Y, $"Q1.y of '{vector.Message}'");
        }
    }

    [TestMethod]
    public void MapToCurve_Zero_TakesTheExceptionalCaseAndLandsOnTheCurve()
    {
        var point = P384HashToCurve.MapToCurve(BigInteger.Zero);

        Assert.IsTrue(point.IsOnCurve());
        Assert.IsFalse(point.IsIdentity);
    }

    [TestMethod]
    public void MapToCurve_ManySmallInputs_AlwaysLandOnTheCurveWithTheSignOfU()
    {
        for (var u = 1; u <= 20; u++)
        {
            var point = P384HashToCurve.MapToCurve(u);

            Assert.IsTrue(point.IsOnCurve(), $"u = {u}");
            Assert.AreEqual(P384Field.IsOdd(u), P384Field.IsOdd(point.Y), $"sgn0 for u = {u}");
        }
    }

    [TestMethod]
    public void HashToScalar_IsBelowTheOrderAndDependsOnTheTag()
    {
        var first = P384HashToCurve.HashToScalar([1], TestBytes.Ascii("tag-one"));
        var second = P384HashToCurve.HashToScalar([1], TestBytes.Ascii("tag-two"));

        Assert.IsLessThan(P384Curve.GroupOrder, first);
        Assert.AreNotEqual(first, second);
        Assert.AreEqual(first, P384HashToCurve.HashToScalar([1], TestBytes.Ascii("tag-one")));
    }
}
