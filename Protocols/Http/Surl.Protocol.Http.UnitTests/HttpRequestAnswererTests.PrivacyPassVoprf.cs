using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>The Privacy Pass issuer for token type 1, VOPRF(P-384, SHA-384) (ADR-0224, RFC 9578 section 5; BL-2812).</summary>
public sealed partial class HttpRequestAnswererTests
{
    private static (PrivacyPassTokenRequester Requester, PendingVoprfIssuance Pending) BeginVoprf(VoprfTokenKey key, string path = "/hello.txt")
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(VoprfTokenFormat.TokenType, "issuer.example", path, "origin.example", out var challenge));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(7, "client"));

        return (requester, requester.BeginVoprfIssuance(challenge!, key));
    }

    [TestMethod]
    public async Task AnswerAsync_DirectoryOfBothTypes_ListsTypeTwoThenTypeOne()
    {
        var endpoint = PrivacyPassTestKeys.BothEndpoint();

        var answer = await DirectoryAnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), endpoint);

        Assert.IsTrue(IssuerDirectory.TryRead(((HttpAnswerBody.Bytes)answer.Body).Content.Span, out var directory));
        CollectionAssert.AreEqual(new[] { 2, 1 }, directory!.TokenKeys.Select(key => key.TokenType).ToArray());
        CollectionAssert.AreEqual(PrivacyPassTestKeys.VoprfKey.PublicKey.EncodedKey.ToArray(), directory.TokenKeys[1].TokenKey);
    }

    [TestMethod]
    public async Task AnswerAsync_DirectoryOfTypeOneOnly_ListsOneKey()
    {
        var answer = await DirectoryAnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), PrivacyPassTestKeys.VoprfEndpoint());

        Assert.IsTrue(IssuerDirectory.TryRead(((HttpAnswerBody.Bytes)answer.Body).Content.Span, out var directory));
        Assert.AreEqual(1, Assert.ContainsSingle(directory!.TokenKeys).TokenType);
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeOneTokenRequest_Is200WithAResponseTheClientFinalizes()
    {
        foreach (var endpoint in new[] { PrivacyPassTestKeys.VoprfEndpoint(), PrivacyPassTestKeys.BothEndpoint() })
        {
            var (requester, pending) = BeginVoprf(PrivacyPassTestKeys.VoprfKey.PublicKey);

            var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(pending.Request.Encode()), TestContext.CancellationToken);

            Assert.AreEqual(HttpStatus.Ok, answer.Status);
            Assert.AreEqual("application/private-token-response", PassFieldOf(answer, "Content-Type"));
            Assert.AreEqual("145", PassFieldOf(answer, "Content-Length"));
            Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, ((HttpAnswerBody.Bytes)answer.Body).Content.Span, out var token));
            Assert.AreEqual(1, token!.TokenType);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeTwoRequestAtABothEndpoint_StillGoesToTheBlindRsaIssuer()
    {
        var endpoint = PrivacyPassTestKeys.BothEndpoint();

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey)), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.AreEqual("256", PassFieldOf(answer, "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeOneIssuance_PublishesTokenIssuedWithTheTypeOneKeyId()
    {
        var endpoint = PrivacyPassTestKeys.BothEndpoint();
        var (_, pending) = BeginVoprf(PrivacyPassTestKeys.VoprfKey.PublicKey);

        var published = Assert.ContainsSingle(await IssuerEventsAsync(PrivacyPassPost(pending.Request.Encode()), endpoint));

        Assert.AreEqual(new PrivacyPassEvent(1, PrivacyPassAction.TokenIssued, "/privacy-pass/token-request", Convert.ToHexString(PrivacyPassTestKeys.VoprfKey.PublicKey.KeyId), string.Empty), published);
    }

    [TestMethod]
    public async Task AnswerAsync_RefusedTypeOneIssuances_PublishIssuanceRefusedWithTheirReasons()
    {
        var endpoint = PrivacyPassTestKeys.VoprfEndpoint();
        var good = BeginVoprf(PrivacyPassTestKeys.VoprfKey.PublicKey).Pending.Request.Encode();
        var unknownKey = (byte[])good.Clone();
        unknownKey[2] ^= 0xFF;
        var outOfRange = (byte[])good.Clone();
        outOfRange[3] = 4;
        var typeTwo = PrivacyPassRequestBytes(PrivacyPassTestKeys.Issuer().TokenKey);
        (byte[] Body, string Reason)[] cases =
        [
            (good[..51], "truncated-request"),
            (unknownKey, "unknown-key-id"),
            (outOfRange, "out-of-range"),
            (typeTwo, "unsupported-type"),
        ];

        foreach (var (body, reason) in cases)
        {
            var published = Assert.ContainsSingle(await IssuerEventsAsync(PrivacyPassPost(body), endpoint), reason);

            Assert.AreEqual(PrivacyPassAction.IssuanceRefused, published.Action, reason);
            Assert.AreEqual(reason, published.Reason);
            Assert.AreEqual(Convert.ToHexString(PrivacyPassTestKeys.VoprfKey.PublicKey.KeyId), published.KeyId);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_ATypeOneRefusal_Is422()
    {
        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.VoprfEndpoint()).AnswerAsync(PrivacyPassPost(new byte[52]), TestContext.CancellationToken);

        Assert.AreEqual(422, answer.Status.Code);
    }

    [TestMethod]
    public void Constructor_NoIssuer_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PrivacyPassIssuerEndpoint((TokenIssuer?)null, (VoprfTokenIssuer?)null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassIssuerEndpoint(null!, "/p"));
    }
}
