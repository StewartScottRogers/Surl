using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>The Privacy Pass origin for token type 1, VOPRF(P-384, SHA-384) (ADR-0224, RFC 9577 and RFC 9578 section 5; BL-2812).</summary>
public sealed partial class PrivacyPassOriginTests
{
    private static string VoprfKeyIdText => Convert.ToHexString(PrivacyPassTestKeys.VoprfKey.PublicKey.KeyId);

    private static PrivacyPassOriginRequirement VoprfOrigin(bool alsoBlindRsa = false, string path = Path) =>
        new(alsoBlindRsa ? Issuer.TokenKey : null, PrivacyPassTestKeys.VoprfKey, [path]);

    private static TokenChallenge VoprfChallengeFor(string path = Path)
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(VoprfTokenFormat.TokenType, Host, path, Host, out var challenge));

        return challenge!;
    }

    private static VoprfToken VoprfTokenFor(TokenChallenge challenge, int seed = 1)
    {
        var issuer = PrivacyPassTestKeys.VoprfIssuer();
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(seed, "client"));
        var pending = requester.BeginVoprfIssuance(challenge, PrivacyPassTestKeys.VoprfKey.PublicKey);
        Assert.AreEqual(IssuanceFault.None, issuer.Issue(pending.Request.Encode(), out var response));
        Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, response, out var token));

        return token!;
    }

    private static string VoprfHeader(VoprfToken token) => PrivateTokenHeaders.FormatAuthorization(token);

    private static string[] ChallengeFieldsOf(HttpAnswer answer) => [.. answer.Fields.Where(field => field.Key == "WWW-Authenticate").Select(field => field.Value)];

    [TestMethod]
    public async Task AnswerAsync_TypeOneOnlyWithoutAToken_Is401WithOneTypeOneChallengeAndTheTokenKey()
    {
        var answer = await AnswerAsync(Get(), VoprfOrigin());

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        var parameters = PrivateTokenHeaders.ReadChallenges(Assert.ContainsSingle(ChallengeFieldsOf(answer))).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));
        Assert.AreEqual(1, challenge!.TokenType);
        CollectionAssert.AreEqual(VoprfChallengeFor().Encode(), parameters.ChallengeBytes);
        CollectionAssert.AreEqual(PrivacyPassTestKeys.VoprfKey.PublicKey.EncodedKey.ToArray(), parameters.TokenKey);
    }

    [TestMethod]
    public async Task AnswerAsync_TypeOneAndTwoWithoutAToken_Is401WithAChallengePerTypeAndAnEventForEach()
    {
        var origin = VoprfOrigin(alsoBlindRsa: true);

        var events = await PublishedForAsync(null, origin);
        var answer = await AnswerAsync(Get(), origin);

        Assert.HasCount(2, ChallengeFieldsOf(answer));
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.ChallengeSent, Path, KeyIdText, string.Empty), events.Events[0]);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.ChallengeSent, Path, VoprfKeyIdText, string.Empty), events.Events[1]);
        Assert.HasCount(2, events.Events);
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeOneTokenForTheChallenge_IsServedOnceAndASecondUseIsRefusedAlreadySpent()
    {
        var origin = VoprfOrigin();
        var authorization = VoprfHeader(VoprfTokenFor(VoprfChallengeFor()));

        var first = await AnswerAsync(Get(authorization: authorization), origin);
        var events = new RecordingSurlEventPublisher();
        var second = await AnswerAsync(Get(authorization: authorization), origin, events: events);

        Assert.AreEqual(HttpStatus.Ok, first.Status);
        Assert.AreEqual(HttpStatus.Unauthorized, second.Status);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenRefused, Path, VoprfKeyIdText, "already-spent"), Assert.ContainsSingle(events.Events));
        Assert.AreEqual(1, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_AnAcceptedTypeOneToken_PublishesTokenAcceptedWithTheTypeOneKeyId()
    {
        var events = await PublishedForAsync(VoprfHeader(VoprfTokenFor(VoprfChallengeFor())), VoprfOrigin(alsoBlindRsa: true));

        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenAccepted, Path, VoprfKeyIdText, string.Empty), events.Events[0]);
    }

    [TestMethod]
    public async Task AnswerAsync_BothTypesTrusted_AcceptsATokenOfEachType()
    {
        var origin = VoprfOrigin(alsoBlindRsa: true);

        var typeOne = await AnswerAsync(Get(authorization: VoprfHeader(VoprfTokenFor(VoprfChallengeFor()))), origin);
        var typeTwo = await AnswerAsync(Get(authorization: Header(TokenFor(ChallengeFor(issuerName: Host), seed: 2))), origin);

        Assert.AreEqual(HttpStatus.Ok, typeOne.Status);
        Assert.AreEqual(HttpStatus.Ok, typeTwo.Status);
        Assert.AreEqual(2, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeOneTokenForAnotherPath_IsRefusedWrongChallengeAndNotBurned()
    {
        var origin = VoprfOrigin();
        var events = new RecordingSurlEventPublisher();

        var answer = await AnswerAsync(Get(authorization: VoprfHeader(VoprfTokenFor(VoprfChallengeFor("/other")))), origin, events: events);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenRefused, Path, VoprfKeyIdText, "wrong-challenge"), Assert.ContainsSingle(events.Events));
        Assert.AreEqual(0, origin.SpentTokens.Count);
    }

    [TestMethod]
    public async Task AnswerAsync_BadTypeOneTokens_AreRefusedWithTheirReasons()
    {
        var origin = VoprfOrigin();
        var good = VoprfTokenFor(VoprfChallengeFor()).Encode();
        var unknownKey = (byte[])good.Clone();
        unknownKey[66] ^= 1;
        var badAuthenticator = (byte[])good.Clone();
        badAuthenticator[^1] ^= 1;
        var wrongType = (byte[])good.Clone();
        wrongType[1] = 3;
        (byte[] Token, string Reason)[] cases =
        [
            (good[..100], "malformed"),
            (wrongType, "wrong-type"),
            (unknownKey, "unknown-key"),
            (badAuthenticator, "bad-signature"),
        ];

        foreach (var (token, reason) in cases)
        {
            var events = new RecordingSurlEventPublisher();

            var answer = await AnswerAsync(Get(authorization: $"PrivateToken token=\"{Convert.ToBase64String(token).Replace('+', '-').Replace('/', '_')}\""), origin, events: events);

            Assert.AreEqual(HttpStatus.Unauthorized, answer.Status, reason);
            Assert.AreEqual(reason, ((PrivacyPassEvent)Assert.ContainsSingle(events.Events)).Reason);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeTwoTokenAtATypeOneOnlyOrigin_IsMalformed()
    {
        var events = new RecordingSurlEventPublisher();

        var answer = await AnswerAsync(Get(authorization: Header(TokenFor(ChallengeFor()))), VoprfOrigin(), events: events);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenRefused, Path, VoprfKeyIdText, "malformed"), Assert.ContainsSingle(events.Events));
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeOneTokenAtATypeTwoOnlyOrigin_IsMalformedAndNamesTheTypeTwoKey()
    {
        var events = new RecordingSurlEventPublisher();

        var answer = await AnswerAsync(Get(authorization: VoprfHeader(VoprfTokenFor(VoprfChallengeFor()))), Origin(), events: events);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenRefused, Path, KeyIdText, "malformed"), Assert.ContainsSingle(events.Events));
    }

    [TestMethod]
    public void Constructor_NeitherKey_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassOriginRequirement(null, null, [Path]));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassOriginRequirement(null!, [Path]));
        Assert.IsNull(VoprfOrigin().TokenKey);
        Assert.IsNotNull(VoprfOrigin().VoprfKey);
    }
}
