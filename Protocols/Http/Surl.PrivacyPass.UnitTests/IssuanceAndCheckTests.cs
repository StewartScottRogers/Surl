namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class IssuanceAndCheckTests
{
    private static readonly TokenIssuer Issuer = new(TestKeys.Rfc);

    private static TokenChallenge ChallengeFor(string path)
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild("issuer.example", path, "origin.example", out var challenge));
        return challenge!;
    }

    private static byte[] IssueTokenFor(TokenChallenge challenge, TokenIssuer issuer)
    {
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(7, "client"));
        var pending = requester.BeginIssuance(challenge, issuer.TokenKey);
        Assert.AreEqual(IssuanceFault.None, issuer.Issue(pending.Request.Encode(), out var response));
        Assert.IsTrue(requester.TryFinishIssuance(pending, response, out var token));
        return token!.Encode();
    }

    [TestMethod]
    public void FullIssuance_PrepareBlindSignFinalize_GivesATokenTheOriginAccepts()
    {
        var challenge = ChallengeFor("/hello.txt");

        var token = IssueTokenFor(challenge, Issuer);

        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([Issuer.TokenKey]).Check(token, challenge));
    }

    [TestMethod]
    public void Check_ATokenForAnotherChallenge_IsWrongChallenge()
    {
        var token = IssueTokenFor(ChallengeFor("/a"), Issuer);

        Assert.AreEqual(TokenCheckResult.WrongChallenge, new PrivacyPassTokenChecker([Issuer.TokenKey]).Check(token, ChallengeFor("/b")));
    }

    [TestMethod]
    public void Check_ATokenFromAnotherKey_IsUnknownKey()
    {
        var challenge = ChallengeFor("/a");
        var otherIssuer = new TokenIssuer(TestKeys.Other);
        var token = IssueTokenFor(challenge, otherIssuer);

        Assert.AreEqual(TokenCheckResult.UnknownKey, new PrivacyPassTokenChecker([Issuer.TokenKey]).Check(token, challenge));
        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([Issuer.TokenKey, otherIssuer.TokenKey]).Check(token, challenge));
    }

    [TestMethod]
    public void Check_AWrongTypeABadSignatureAndABadLength_AreEachRefusedByName()
    {
        var challenge = ChallengeFor("/a");
        var token = IssueTokenFor(challenge, Issuer);
        var wrongType = (byte[])token.Clone();
        wrongType[1] = 1;
        var badSignature = (byte[])token.Clone();
        badSignature[^1] ^= 1;
        var checker = new PrivacyPassTokenChecker([Issuer.TokenKey]);

        Assert.AreEqual(TokenCheckResult.WrongType, checker.Check(wrongType, challenge));
        Assert.AreEqual(TokenCheckResult.BadSignature, checker.Check(badSignature, challenge));
        Assert.AreEqual(TokenCheckResult.Malformed, checker.Check(token[..353], challenge));
        Assert.AreEqual(TokenCheckResult.Malformed, checker.Check([], challenge));
    }

    [TestMethod]
    public void ReasonName_EveryResult_HasItsName()
    {
        Assert.AreEqual("accepted", PrivacyPassTokenChecker.ReasonName(TokenCheckResult.Accepted));
        Assert.AreEqual("malformed", PrivacyPassTokenChecker.ReasonName(TokenCheckResult.Malformed));
        Assert.AreEqual("wrong-type", PrivacyPassTokenChecker.ReasonName(TokenCheckResult.WrongType));
        Assert.AreEqual("unknown-key", PrivacyPassTokenChecker.ReasonName(TokenCheckResult.UnknownKey));
        Assert.AreEqual("wrong-challenge", PrivacyPassTokenChecker.ReasonName(TokenCheckResult.WrongChallenge));
        Assert.AreEqual("bad-signature", PrivacyPassTokenChecker.ReasonName(TokenCheckResult.BadSignature));
    }

    [TestMethod]
    public void Constructors_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassTokenChecker(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TokenIssuer(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassTokenChecker([]).Check(new byte[354], null!));
    }

    [TestMethod]
    public void Issue_EveryRefusal_HasItsNamedFault()
    {
        var good = new TokenRequest(Issuer.TokenKey.TruncatedKeyId, new byte[256]).Encode();
        var wrongKeyId = (byte[])good.Clone();
        wrongKeyId[2] ^= 1;
        var tooBig = (byte[])good.Clone();
        Array.Fill(tooBig, (byte)0xFF, 3, 256);
        var wrongType = (byte[])good.Clone();
        wrongType[1] = 9;

        Assert.AreEqual(IssuanceFault.TruncatedRequest, Issuer.Issue(good[..258], out var none));
        Assert.IsEmpty(none);
        Assert.AreEqual(IssuanceFault.UnsupportedType, Issuer.Issue(wrongType, out _));
        Assert.AreEqual(IssuanceFault.UnknownKeyId, Issuer.Issue(wrongKeyId, out _));
        Assert.AreEqual(IssuanceFault.BlindedMessageOutOfRange, Issuer.Issue(tooBig, out _));
    }

    [TestMethod]
    public void Issue_ABlindedMessageOfZero_IsSignedAsZero()
    {
        var request = new TokenRequest(Issuer.TokenKey.TruncatedKeyId, new byte[256]).Encode();

        Assert.AreEqual(IssuanceFault.None, Issuer.Issue(request, out var response));
        Assert.AreEqual(256, response.Length);
        Assert.AreEqual(0, response.Max());
    }
}
