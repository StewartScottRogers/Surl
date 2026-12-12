using Surl.Jose;

namespace Surl.Dpop.UnitTests;

[TestClass]
public class DpopProofPolicyTests
{
    [TestMethod]
    public void AlgsParameter_Default_IsTheThreeNamesSortedAndSpaceJoined()
    {
        Assert.AreEqual("ES256 PS256 RS256", new DpopProofPolicy().AlgsParameter);
        Assert.AreEqual(TimeSpan.FromSeconds(300), new DpopProofPolicy().IatWindow);
    }

    [TestMethod]
    public void Allows_OnlyTheListedAlgorithm_RefusesTheOthersNoneAndSymmetricNames()
    {
        var policy = new DpopProofPolicy([JwsAlgorithm.Ps256], 60);

        Assert.AreEqual("PS256", policy.AlgsParameter);
        Assert.IsTrue(policy.Allows("PS256"));
        Assert.IsFalse(policy.Allows("ES256"));
        Assert.IsFalse(policy.Allows("none"));
        Assert.IsFalse(policy.Allows("HS256"));
        Assert.IsFalse(policy.Allows("es256"));
    }

    [TestMethod]
    public void Constructor_EmptyAlgorithmList_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DpopProofPolicy([], 60));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3601)]
    public void Constructor_WindowOutsideOneToThreeThousandSixHundred_Throws(int seconds)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DpopProofPolicy(null, seconds));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3600)]
    public void Constructor_WindowAtTheEdges_IsKept(int seconds)
    {
        Assert.AreEqual(TimeSpan.FromSeconds(seconds), new DpopProofPolicy(null, seconds).IatWindow);
    }
}
