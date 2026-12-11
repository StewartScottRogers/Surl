using System.Text.Json;

namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 6749 section 6 through the endpoint the HTTP server hosts: the code and device grants give a refresh token and
/// <c>grant_type=refresh_token</c> exchanges it, rotating it (ADR-0211).
/// </summary>
[TestClass]
public sealed class RefreshTokenFlowTests
{
    private const string FirstRefreshToken = FixedProviderRandom.FirstThirtyTwoBytesBase64Url;

    [TestMethod]
    public async Task DevicePoll_WithRefreshTokensServed_AlsoGivesARefreshToken()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);

        var answer = await harness.ApprovedPollAsync();

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual(FirstRefreshToken, DeviceFlowHarness.MemberOf(answer, "refresh_token"));
    }

    [TestMethod]
    public async Task DevicePoll_WithNoRefreshTokensServed_GivesNone()
    {
        var harness = new DeviceFlowHarness();

        var answer = await harness.ApprovedPollAsync();

        Assert.IsFalse(JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement.TryGetProperty("refresh_token", out _));
        Assert.IsNull(harness.Provider.RefreshTokens);
    }

    [TestMethod]
    public async Task CodeExchange_WithRefreshTokensServed_AlsoGivesARefreshToken()
    {
        var refreshes = new OAuth2RefreshTokenBook(new ManualTimeProvider(CodeFlowHarness.Start), new SequentialProviderRandom());
        var harness = new CodeFlowHarness(refreshTokens: refreshes);
        var code = await harness.CodeAsync("pub");

        var answer = await harness.ExchangeAsync(CodeFlowHarness.ExchangeBody(code));

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual(FirstRefreshToken, DeviceFlowHarness.MemberOf(answer, "refresh_token"));
        Assert.AreSame(refreshes, harness.Provider.RefreshTokens);
    }

    [TestMethod]
    public async Task Refresh_ALiveRefreshToken_GivesANewLiveAccessTokenAndAnotherRefreshToken()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var first = await harness.ApprovedPollAsync();

        var answer = await harness.RefreshAsync(DeviceFlowHarness.MemberOf(first, "refresh_token"));

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("Bearer", DeviceFlowHarness.MemberOf(answer, "token_type"));
        Assert.AreEqual("read write", DeviceFlowHarness.MemberOf(answer, "scope"));
        Assert.AreNotEqual(DeviceFlowHarness.MemberOf(first, "refresh_token"), DeviceFlowHarness.MemberOf(answer, "refresh_token"));
        Assert.AreEqual("no-store", CodeFlowHarness.Field(answer, "Cache-Control"));
        var accepted = harness.Provider.TryAcceptToken(System.Text.Encoding.Latin1.GetBytes(DeviceFlowHarness.MemberOf(answer, "access_token")), out var principal);
        Assert.IsTrue(accepted);
        Assert.AreEqual(new OAuth2Principal("alice", "app", "read write"), principal);
    }

    [TestMethod]
    public async Task Refresh_TheRotatedRefreshToken_WorksAndTheSpentOneIsInvalidGrant()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var first = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "refresh_token");
        var second = DeviceFlowHarness.MemberOf(await harness.RefreshAsync(first), "refresh_token");

        var replay = await harness.RefreshAsync(first);
        var rotated = await harness.RefreshAsync(second);

        Assert.AreEqual(400, replay.Status.Code);
        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(replay));
        Assert.AreEqual(200, rotated.Status.Code);
    }

    [TestMethod]
    public async Task Refresh_ARevokedUnknownOrExpiredRefreshToken_IsInvalidGrant()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var revoked = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "refresh_token");
        harness.Refreshes.Revoke("refresh-1");
        var expiring = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "refresh_token");
        harness.Clock.Advance(TimeSpan.FromSeconds(OAuth2RefreshTokenBook.DefaultLifetimeSeconds));

        var answers = new[]
        {
            await harness.RefreshAsync(revoked),
            await harness.RefreshAsync("never-issued"),
            await harness.RefreshAsync(expiring),
        };

        foreach (var answer in answers)
        {
            Assert.AreEqual(400, answer.Status.Code);
            Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(answer));
            Assert.DoesNotContain(revoked, CodeFlowHarness.BodyText(answer));
        }
    }

    [TestMethod]
    public async Task Refresh_AnotherClientsRefreshToken_IsInvalidGrantAndLeavesItLive()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var token = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "refresh_token");

        var stolen = await harness.RefreshAsync(token, authorization: null, extra: "&client_id=pub");
        var owner = await harness.RefreshAsync(token);

        Assert.AreEqual("invalid_grant", DeviceFlowHarness.ErrorOf(stolen));
        Assert.AreEqual(200, owner.Status.Code);
    }

    [TestMethod]
    public async Task Refresh_APublicClientWithClientIdAlone_IsAnswered()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var answer = await harness.AskAsync("client_id=pub");
        var deviceCode = DeviceFlowHarness.MemberOf(answer, "device_code");
        harness.Devices.Decide(harness.Devices.List()[0].UserCode, approve: true, subject: null);
        var polled = await harness.PollAsync(deviceCode, authorization: null, extra: "&client_id=pub");

        var refreshed = await harness.RefreshAsync(DeviceFlowHarness.MemberOf(polled, "refresh_token"), authorization: null, extra: "&client_id=pub");

        Assert.AreEqual(200, refreshed.Status.Code);
        Assert.IsFalse(JsonDocument.Parse(CodeFlowHarness.BodyText(refreshed)).RootElement.TryGetProperty("scope", out _));
    }

    [TestMethod]
    public async Task Refresh_ANarrowerScope_NarrowsTheAccessTokenAndKeepsTheRefreshTokensScope()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var first = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "refresh_token");

        var narrowed = await harness.RefreshAsync(first, extra: "&scope=read");
        var wholeAgain = await harness.RefreshAsync(DeviceFlowHarness.MemberOf(narrowed, "refresh_token"));

        Assert.AreEqual("read", DeviceFlowHarness.MemberOf(narrowed, "scope"));
        Assert.AreEqual("read write", DeviceFlowHarness.MemberOf(wholeAgain, "scope"));
    }

    [TestMethod]
    public async Task Refresh_AWiderOrMalformedScope_IsInvalidScopeAndAWiderOneSpendsNothing()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var token = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "refresh_token");

        var wider = await harness.RefreshAsync(token, extra: "&scope=read%20admin");
        var malformed = await harness.RefreshAsync(token, extra: "&scope=%22bad");
        var stillLive = await harness.RefreshAsync(token);

        Assert.AreEqual("invalid_scope", DeviceFlowHarness.ErrorOf(wider));
        Assert.AreEqual("invalid_scope", DeviceFlowHarness.ErrorOf(malformed));
        Assert.AreEqual(200, stillLive.Status.Code);
    }

    [TestMethod]
    public async Task Refresh_AScopeAskedForWhereNoneWasGranted_IsInvalidScope()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var (deviceCode, userCode) = await harness.IssueAsync();
        harness.Devices.Decide(userCode, approve: true, subject: null);
        var token = DeviceFlowHarness.MemberOf(await harness.PollAsync(deviceCode), "refresh_token");

        var answer = await harness.RefreshAsync(token, extra: "&scope=read");

        Assert.AreEqual("invalid_scope", DeviceFlowHarness.ErrorOf(answer));
    }

    [TestMethod]
    public async Task Refresh_WithNoRefreshTokenParameter_IsInvalidRequest()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);

        var answer = await harness.SendAsync("POST", "/oauth2/token", "grant_type=refresh_token", DeviceFlowHarness.BasicApp, DeviceFlowHarness.Origin);

        Assert.AreEqual("invalid_request", DeviceFlowHarness.ErrorOf(answer));
    }

    [TestMethod]
    public async Task Refresh_WithRefreshTokensNotServed_IsUnsupportedGrantType()
    {
        var harness = new DeviceFlowHarness();

        var answer = await harness.RefreshAsync("anything");

        Assert.AreEqual("unsupported_grant_type", DeviceFlowHarness.ErrorOf(answer));
    }

    [TestMethod]
    public async Task Refresh_WithJwtAccessTokensAndNoIssuerKnown_Is503AndSpendsNothing()
    {
        var harness = new DeviceFlowHarness(jwtAccessTokens: true, servesRefreshTokens: true);
        var token = harness.Refreshes.Issue("app", "alice", "read").Value;

        var refused = await harness.RefreshAsync(token, origin: null);
        var answered = await harness.RefreshAsync(token);

        Assert.AreEqual(503, refused.Status.Code);
        Assert.AreEqual(200, answered.Status.Code);
        Assert.AreEqual(2, DeviceFlowHarness.MemberOf(answered, "access_token").Count(character => character == '.'));
    }

    [TestMethod]
    public async Task Refresh_WithOpaqueAccessTokensAndNoIssuerKnown_IsStillAnswered()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var token = harness.Refreshes.Issue("app", "alice", "read").Value;

        var answer = await harness.RefreshAsync(token, origin: null);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task ClientCredentials_WithRefreshTokensServed_GetsNoRefreshToken()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);

        var answer = await harness.SendAsync("POST", "/oauth2/token", "grant_type=client_credentials", DeviceFlowHarness.BasicApp, DeviceFlowHarness.Origin);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.IsFalse(JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement.TryGetProperty("refresh_token", out _));
    }

    [TestMethod]
    public async Task ChallengeForRefusedToken_AnAccessTokenPastItsExpiryOnTheInjectedClock_IsTheSection31InvalidTokenChallenge()
    {
        var harness = new DeviceFlowHarness(servesRefreshTokens: true);
        var access = DeviceFlowHarness.MemberOf(await harness.ApprovedPollAsync(), "access_token");
        var bytes = System.Text.Encoding.Latin1.GetBytes(access);
        var whileLive = harness.Provider.ChallengeForRefusedToken(bytes);
        harness.Clock.Advance(TimeSpan.FromSeconds(3600));

        var expired = harness.Provider.ChallengeForRefusedToken(bytes);

        Assert.IsNull(whileLive);
        Assert.AreEqual("Bearer realm=\"surl\", error=\"invalid_token\"", expired);
        Assert.AreEqual(OpenIdProvider.InvalidTokenChallenge, expired);
        Assert.DoesNotContain("error_description", expired!);
        Assert.IsNull(harness.Provider.ChallengeForRefusedToken("never-issued"u8));
    }
}
