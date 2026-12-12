using System.Numerics;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class PrivacyPassTokenRequesterTests
{
    private static readonly TokenChallenge Challenge = MakeChallenge();

    private static TokenChallenge MakeChallenge()
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild("issuer.example", "/x", "origin.example", out var challenge));
        return challenge!;
    }

    private static byte[] RequestFor(long seed, string label)
    {
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(seed, label));
        return requester.BeginIssuance(Challenge, TestKeys.RfcTokenKey).Request.Encode();
    }

    [TestMethod]
    public void BeginIssuance_ASeededSource_RepeatsForOneSeedAndLabelAndDiffersByLabel()
    {
        CollectionAssert.AreEqual(RequestFor(3, "client"), RequestFor(3, "client"));
        CollectionAssert.AreNotEqual(RequestFor(3, "client"), RequestFor(3, "other"));
        CollectionAssert.AreNotEqual(RequestFor(3, "client"), RequestFor(4, "client"));
        Assert.AreEqual(259, RequestFor(3, "client").Length);
    }

    [TestMethod]
    public void TryFinishIssuance_AResponseThatIsNotTheIssuersAnswer_IsRefused()
    {
        var issuer = new TokenIssuer(TestKeys.Rfc);
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "c"));
        var pending = requester.BeginIssuance(Challenge, issuer.TokenKey);
        Assert.AreEqual(IssuanceFault.None, issuer.Issue(pending.Request.Encode(), out var response));
        var tampered = (byte[])response.Clone();
        tampered[10] ^= 1;

        Assert.IsFalse(requester.TryFinishIssuance(pending, tampered, out var none));
        Assert.IsNull(none);
        Assert.IsFalse(requester.TryFinishIssuance(pending, response[..255], out _));
        Assert.IsTrue(requester.TryFinishIssuance(pending, response, out var token));
        Assert.AreEqual(354, token!.Encode().Length);
    }

    [TestMethod]
    public void BeginIssuance_AnUnusableArgument_Throws()
    {
        var requester = new PrivacyPassTokenRequester(new CryptographicPrivacyPassRandom());
        var key = TestKeys.RfcTokenKey;
        var type1 = new TokenChallenge(1, "issuer.example", [], "");

        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassTokenRequester(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.BeginIssuance(null!, key));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.BeginIssuance(Challenge, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.BeginIssuance(null!, key, new byte[32], new byte[48], BigInteger.One));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.BeginIssuance(Challenge, null!, new byte[32], new byte[48], BigInteger.One));
        Assert.ThrowsExactly<ArgumentNullException>(() => requester.TryFinishIssuance(null!, new byte[256], out _));
        Assert.ThrowsExactly<ArgumentException>(() => requester.BeginIssuance(type1, key));
        Assert.ThrowsExactly<ArgumentException>(() => requester.BeginIssuance(Challenge, key, new byte[31], new byte[48], BigInteger.One));
    }
}
