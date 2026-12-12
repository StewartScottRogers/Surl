using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>The origin publishes one <see cref="PrivacyPassEvent"/> per decision and a store change per spent token (ADR-0224 decision 6 item 2, BL-2810).</summary>
public sealed partial class PrivacyPassOriginTests
{
    private static string KeyIdText => Convert.ToHexString(Issuer.TokenKey.KeyId);

    private static PrivacyPassEvent[] PassEvents(RecordingSurlEventPublisher events) => [.. events.Events.OfType<PrivacyPassEvent>()];

    private async Task<RecordingSurlEventPublisher> PublishedForAsync(string? authorization, PrivacyPassOriginRequirement? origin = null, string path = Path)
    {
        var events = new RecordingSurlEventPublisher();
        await AnswerAsync(Get(path, authorization), origin, events: events);

        return events;
    }

    [TestMethod]
    public async Task AnswerAsync_NoToken_PublishesChallengeSentWithTheExchangePathAndKeyId()
    {
        var events = await PublishedForAsync(null);

        var published = Assert.ContainsSingle(events.Events);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.ChallengeSent, Path, KeyIdText, string.Empty), published);
    }

    [TestMethod]
    public async Task AnswerAsync_AnAcceptedToken_PublishesTokenAcceptedThenOneStoreChangeAndNoSecret()
    {
        var spent = new PrivacyPassSpentTokens();
        var token = TokenFor(ChallengeFor());
        var events = await PublishedForAsync(Header(token), Origin(spent: spent));

        Assert.HasCount(2, events.Events);
        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenAccepted, Path, KeyIdText, string.Empty), events.Events[0]);
        var change = (StoreChangedEvent)events.Events[1];
        Assert.AreEqual(new StoreName("privacy_pass"), change.Store);
        Assert.AreEqual((StoreChangeName)StoreChange.Written, change.Change);
        Assert.AreEqual("spent/1", change.Name);
        Assert.AreEqual(1, change.ExchangeId);
        var everything = string.Join(' ', events.Events.Select(published => published.ToString()));
        Assert.DoesNotContain(Convert.ToHexString(token.Nonce), everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Convert.ToBase64String(token.Encode()), everything, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task AnswerAsync_ASpentToken_PublishesTokenRefusedAlreadySpentAndNoSecondStoreChange()
    {
        var origin = Origin();
        var authorization = Header(TokenFor(ChallengeFor()));
        await AnswerAsync(Get(authorization: authorization), origin);
        var events = new RecordingSurlEventPublisher();

        await AnswerAsync(Get(authorization: authorization), origin, events: events);

        var published = Assert.ContainsSingle(events.Events);
        Assert.AreEqual(PrivacyPassAction.TokenRefused, ((PrivacyPassEvent)published).Action);
        Assert.AreEqual("already-spent", ((PrivacyPassEvent)published).Reason);
    }

    [TestMethod]
    public async Task AnswerAsync_ARefusedToken_PublishesTokenRefusedWithTheDecisionFourReason()
    {
        var challenge = ChallengeFor();
        var good = TokenFor(challenge);
        var wrongType = good.Encode();
        wrongType[1] = 1;
        var badSignature = good.Encode();
        badSignature[^1] ^= 0xFF;
        Assert.IsTrue(Token.TryParse(wrongType, out var wrongTypeToken));
        Assert.IsTrue(Token.TryParse(badSignature, out var badSignatureToken));
        var trustsAnotherKey = new PrivacyPassOriginRequirement(OtherIssuer.TokenKey, [Path]);
        (string Authorization, string Reason, PrivacyPassOriginRequirement? Origin)[] cases =
        [
            ("PrivateToken token=\"@@@\"", "malformed", null),
            ("PrivateToken token=\"AAAA\"", "malformed", null),
            (Header(wrongTypeToken!), "wrong-type", null),
            (Header(good), "unknown-key", trustsAnotherKey),
            (Header(TokenFor(ChallengeFor("/other.txt"))), "wrong-challenge", null),
            (Header(badSignatureToken!), "bad-signature", null),
        ];

        foreach (var (authorization, reason, origin) in cases)
        {
            var published = PassEvents(await PublishedForAsync(authorization, origin)).Single();

            Assert.AreEqual(PrivacyPassAction.TokenRefused, published.Action, reason);
            Assert.AreEqual(reason, published.Reason);
            Assert.AreEqual(Path, published.Path);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_AValidTokenAtTheCap_PublishesTokenRefusedMemoryFullAndNoStoreChange()
    {
        var spent = new PrivacyPassSpentTokens();
        var nonce = new byte[32];
        for (var number = 0; number < PrivacyPassSpentTokens.Capacity; number++)
        {
            BitConverter.TryWriteBytes(nonce, number);
            spent.Spend(nonce);
        }

        var events = await PublishedForAsync(Header(TokenFor(ChallengeFor())), Origin(spent: spent));

        var published = (PrivacyPassEvent)Assert.ContainsSingle(events.Events);
        Assert.AreEqual(PrivacyPassAction.TokenRefused, published.Action);
        Assert.AreEqual("memory-full", published.Reason);
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestWithNoUsableHost_PublishesNothing()
    {
        var events = new RecordingSurlEventPublisher();

        await AnswerAsync(Get(host: null), events: events);

        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task AnswerAsync_AChosenErrorFault_PublishesNoPrivacyPassEvent()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = Path, Reply = "503" });
        var events = new RecordingSurlEventPublisher();

        await AnswerAsync(Get(), plan: plan, events: events);

        Assert.IsEmpty(PassEvents(events));
    }
}
