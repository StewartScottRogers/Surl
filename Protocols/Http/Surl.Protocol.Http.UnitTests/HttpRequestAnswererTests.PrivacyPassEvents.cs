using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>The issuer publishes one <see cref="PrivacyPassEvent"/> per issuance it answers or refuses for a reason of ADR-0224 decision 6 (BL-2810).</summary>
public sealed partial class HttpRequestAnswererTests
{
    private async Task<PrivacyPassEvent[]> IssuerEventsAsync(HttpRequest request, PrivacyPassIssuerEndpoint endpoint)
    {
        var events = new RecordingSurlEventPublisher();
        await PrivacyPassAnswerer(endpoint, events: events).AnswerAsync(request, TestContext.CancellationToken);

        return [.. events.Events.OfType<PrivacyPassEvent>()];
    }

    [TestMethod]
    public async Task AnswerAsync_AnIssuedToken_PublishesTokenIssuedWithTheKeyIdAndNoSecret()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();

        var published = Assert.ContainsSingle(await IssuerEventsAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey)), endpoint));

        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenIssued, "/privacy-pass/token-request", Convert.ToHexString(endpoint.Issuer!.TokenKey.KeyId), string.Empty), published);
    }

    [TestMethod]
    public async Task AnswerAsync_ARefusedIssuance_PublishesIssuanceRefusedWithItsReason()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var good = PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey);
        var wrongType = (byte[])good.Clone();
        wrongType[1] = 1;
        var unknownKey = (byte[])good.Clone();
        unknownKey[2] ^= 0xFF;
        var outOfRange = (byte[])good.Clone();
        Array.Fill(outOfRange, (byte)0xFF, 3, outOfRange.Length - 3);
        var chunkedTooLarge = new HttpRequest("POST", "/privacy-pass/token-request", "example.test", [new("Content-Type", TokenRequestType)], new UnannouncedLengthBody(new byte[1025]));
        (HttpRequest Request, string Reason)[] cases =
        [
            (PrivacyPassPost(good, contentType: "application/json"), "unsupported-media-type"),
            (PrivacyPassPost(good, accept: "application/json"), "unsupported-media-type"),
            (PrivacyPassPost(good[..258]), "truncated-request"),
            (PrivacyPassPost(wrongType), "unsupported-type"),
            (PrivacyPassPost(unknownKey), "unknown-key-id"),
            (PrivacyPassPost(outOfRange), "out-of-range"),
            (PrivacyPassPost(new byte[1025]), "too-large"),
            (chunkedTooLarge, "too-large"),
        ];

        foreach (var (request, reason) in cases)
        {
            var published = Assert.ContainsSingle(await IssuerEventsAsync(request, endpoint), reason);

            Assert.AreEqual(PrivacyPassAction.IssuanceRefused, published.Action, reason);
            Assert.AreEqual(reason, published.Reason);
            Assert.AreEqual(Convert.ToHexString(endpoint.Issuer!.TokenKey.KeyId), published.KeyId);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_AWrongMethodOrAnUnreadableBody_PublishesNothing()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var unreadable = new HttpRequest("POST", "/privacy-pass/token-request", "example.test", [new("Content-Type", TokenRequestType)], new UnitTestRequestBody(isReadable: false));

        Assert.IsEmpty(await IssuerEventsAsync(Request("GET", "/privacy-pass/token-request"), endpoint));
        Assert.IsEmpty(await IssuerEventsAsync(unreadable, endpoint));
    }
}
