using Surl.Core;
using Surl.HttpServing;
using Surl.OpenIdProvider;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>oauth2</c> store (ADR-0211, decision 6) over a provider made directly, with no server started: its operations through
/// the generic store operations, its events, and reset, snapshot and restore with the instance. Every test that sees a secret
/// or a token value goes on to prove it is nowhere in what the store says.
/// </summary>
[TestClass]
public sealed class OAuth2StoreOperationsTests
{
    private const string Secret = "s3cret-value-9";
    private const string TokenValue = "tok-value-abcdef";

    private static readonly StoreName OAuth2 = new("oauth2");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceWithAProvider_ListsTheSixOperationsWithTheirKinds()
    {
        await using var instance = Create(out _, out _);

        var operations = instance.Stores.DescribeStores().Single(store => store.Store == OAuth2).Operations;

        CollectionAssert.AreEqual(
            new[] { "add_client", "remove_client", "list_clients", "issue_token", "revoke_token", "list_tokens" },
            operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List },
            operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_AddClientThenList_ListsTheIdAndNeverTheSecret()
    {
        await using var instance = Create(out var provider, out _);

        await RunAsync(instance, "add_client", ("id", "app"), ("secret", Secret));
        var listed = await RunAsync(instance, "list_clients");

        CollectionAssert.AreEqual(new[] { "clients[", "id=app", "id=start", "]" }, listed.Written);
        Assert.IsTrue(provider.Clients.Authenticate("app", Secret));
        Assert.IsFalse(listed.Written.Any(line => line.Contains(Secret, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task RunOperationAsync_AddClientTwiceOrEmpty_IsRefusedWithoutTheSecret()
    {
        await using var instance = Create(out _, out _);
        await RunAsync(instance, "add_client", ("id", "app"), ("secret", Secret));

        var duplicate = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "add_client", ("id", "app"), ("secret", Secret)));
        var empty = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "add_client", ("id", ""), ("secret", Secret)));
        var emptySecret = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "add_client", ("id", "x"), ("secret", "")));

        Assert.AreEqual("A client with the id app is already held.", duplicate.Message);
        Assert.AreEqual("A client needs an id and a secret that are not empty.", empty.Message);
        Assert.AreEqual("A client needs an id and a secret that are not empty.", emptySecret.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_RemoveClient_RemovesItAndRefusesAnUnknownOne()
    {
        await using var instance = Create(out var provider, out _);
        await RunAsync(instance, "add_client", ("id", "app"), ("secret", Secret));

        await RunAsync(instance, "remove_client", ("id", "app"));
        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "remove_client", ("id", "app")));

        Assert.IsFalse(provider.Clients.Authenticate("app", Secret));
        Assert.AreEqual("There is no client with the id app.", refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_IssueTokenWithAJkt_BindsTheTokenToThatKeyAndListsTheThumbprintButNotTheValue()
    {
        await using var instance = Create(out var provider, out _);
        var thumbprint = "NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9Xs";

        await RunAsync(instance, "issue_token", ("client", "app"), ("value", TokenValue), ("jkt", thumbprint));
        var listed = await RunAsync(instance, "list_tokens");

        Assert.AreEqual(thumbprint, provider.KeyThumbprintOf(System.Text.Encoding.Latin1.GetBytes(TokenValue)));
        CollectionAssert.Contains(listed.Written, "jkt=" + thumbprint);
        Assert.IsFalse(listed.Written.Any(line => line.Contains(TokenValue, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task RunOperationAsync_IssueTokenWithARandomValueAndAJkt_BindsTheIssuedToken()
    {
        await using var instance = Create(out _, out _);
        var thumbprint = "NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9Xs";

        await RunAsync(instance, "issue_token", ("client", "app"), ("jkt", thumbprint));
        var listed = await RunAsync(instance, "list_tokens");

        CollectionAssert.Contains(listed.Written, "jkt=" + thumbprint);
    }

    [TestMethod]
    [DataRow("short")]
    [DataRow("NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9X=")]
    [DataRow("NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9Xss")]
    public async Task RunOperationAsync_IssueTokenWithAJktThatIsNoThumbprint_IsRefused(string jkt)
    {
        await using var instance = Create(out _, out _);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "issue_token", ("client", "app"), ("jkt", jkt)));

        Assert.AreEqual("jkt must be 43 base64url characters, an RFC 7638 SHA-256 thumbprint.", refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_IssueTokenWithAValue_IsAcceptedAndListedByIdOnly()
    {
        await using var instance = Create(out var provider, out _);

        await RunAsync(instance, "issue_token", ("client", "app"), ("value", TokenValue), ("scope", "read"), ("lifetime_seconds", 120L));
        var listed = await RunAsync(instance, "list_tokens");

        Assert.IsTrue(provider.TryAcceptToken(System.Text.Encoding.Latin1.GetBytes(TokenValue), out var principal));
        Assert.AreEqual("app", principal!.Name);
        CollectionAssert.AreEqual(
            new[] { "tokens[", "id=token-1", "client=app", "subject=app", "scope=read", "remaining_seconds=120", "revoked=False", "]" },
            listed.Written);
        Assert.IsFalse(listed.Written.Any(line => line.Contains(TokenValue, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task RunOperationAsync_IssueTokenWithNoValue_IssuesARandomOneWithTheDefaultLifetimeAndSubject()
    {
        await using var instance = Create(out _, out _);

        await RunAsync(instance, "issue_token", ("client", "app"), ("subject", "alice"));
        var listed = await RunAsync(instance, "list_tokens");

        CollectionAssert.Contains(listed.Written, "subject=alice");
        CollectionAssert.Contains(listed.Written, "remaining_seconds=3600");
    }

    [TestMethod]
    public async Task RunOperationAsync_IssueTokenWithALifetimeOutOfRange_IsRefused()
    {
        await using var instance = Create(out _, out _);

        var tooShort = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "issue_token", ("client", "app"), ("lifetime_seconds", 0L)));
        var tooLong = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "issue_token", ("client", "app"), ("lifetime_seconds", 31536001L)));

        Assert.AreEqual("lifetime_seconds must be 1 to 31536000.", tooShort.Message);
        Assert.AreEqual(tooShort.Message, tooLong.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_RevokeToken_StopsTheProviderHonouringItAndRefusesAnUnknownId()
    {
        await using var instance = Create(out var provider, out _);
        await RunAsync(instance, "issue_token", ("client", "app"), ("value", TokenValue));

        await RunAsync(instance, "revoke_token", ("id", "token-1"));
        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "revoke_token", ("id", "token-1x")));
        var listed = await RunAsync(instance, "list_tokens");

        Assert.IsFalse(provider.TryAcceptToken(System.Text.Encoding.Latin1.GetBytes(TokenValue), out _));
        Assert.AreEqual("There is no token with the id token-1x.", refusal.Message);
        CollectionAssert.Contains(listed.Written, "revoked=True");
    }

    [TestMethod]
    public async Task Events_ChangesToClientsAndTokens_AreWrittenAndDeletedNamingTheClientNeverASecretOrAValue()
    {
        await using var instance = Create(out var provider, out _);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "add_client", ("id", "app"), ("secret", Secret));
        provider.Tokens.Issue("app", "app", null, 60);
        await RunAsync(instance, "issue_token", ("client", "app"), ("value", TokenValue));
        await RunAsync(instance, "revoke_token", ("id", "token-1"));
        await RunAsync(instance, "remove_client", ("id", "app"));

        var changes = Drain(subscription);
        CollectionAssert.AreEqual(
            new[]
            {
                "written client/app",
                "written client/app/token/token-1",
                "written client/app/token/token-2",
                "deleted client/app/token/token-1",
                "deleted client/app",
            },
            changes.Select(change => $"{change.Change} {change.Name}").ToArray());
        Assert.IsTrue(changes.All(change => change.Store == OAuth2));
        Assert.IsFalse(changes.Any(change => change.ToString()!.Contains(Secret, StringComparison.Ordinal)
            || change.ToString()!.Contains(TokenValue, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ResetAsync_DropsEveryTokenAndRuntimeClientAndKeepsTheClientsGivenAtStart()
    {
        await using var instance = Create(out var provider, out _);
        await RunAsync(instance, "add_client", ("id", "runtime"), ("secret", Secret));
        await RunAsync(instance, "issue_token", ("client", "start"), ("value", TokenValue));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "start" }, provider.Clients.Ids().ToArray());
        Assert.IsTrue(provider.Clients.Authenticate("start", "start-secret"));
        Assert.IsEmpty(provider.Tokens.Snapshot().Tokens);
        var reset = Drain(subscription).Single();
        Assert.AreEqual(StoreChange.Reset, reset.Change);
    }

    [TestMethod]
    public async Task SnapshotAndRestore_GiveBackClientsAndTokensWithWhatRemainsOfEachLifetimeAndHoldNoSecretOrValue()
    {
        await using var instance = Create(out var provider, out var clock);
        await RunAsync(instance, "add_client", ("id", "runtime"), ("secret", Secret));
        await RunAsync(instance, "issue_token", ("client", "start"), ("value", TokenValue), ("lifetime_seconds", 100L));
        await RunAsync(instance, "issue_token", ("client", "start"), ("value", "other-value"), ("scope", "read"), ("lifetime_seconds", 100L));
        clock.Advance(TimeSpan.FromSeconds(30));
        var snapshot = await instance.Stores.TakeSnapshotAsync(OAuth2, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromHours(5));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "runtime", "start" }, provider.Clients.Ids().ToArray());
        Assert.IsTrue(provider.Clients.Authenticate("runtime", Secret));
        Assert.IsTrue(provider.TryAcceptToken(System.Text.Encoding.Latin1.GetBytes(TokenValue), out _));
        CollectionAssert.AreEqual(new[] { 70, 70 }, provider.Tokens.Snapshot().Tokens.Select(token => token.RemainingSeconds).ToArray());
        Assert.AreEqual(StoreChange.Restored, Drain(subscription).Single().Change);
        var heldInTheSnapshot = string.Join(' ', provider.Clients.Snapshot().Clients.Select(client => client.SecretSha256))
            + string.Join(' ', provider.Tokens.Snapshot().Tokens.Select(token => token.ValueSha256));
        Assert.DoesNotContain(Secret, heldInTheSnapshot);
        Assert.DoesNotContain(TokenValue, heldInTheSnapshot);
    }

    [TestMethod]
    public async Task DescribeStores_AProviderWithDevices_AddsTheThreeDeviceOperations()
    {
        await using var instance = CreateWithDevices(out _, out _);

        var operations = instance.Stores.DescribeStores().Single(store => store.Store == OAuth2).Operations;

        CollectionAssert.AreEqual(
            new[] { "add_client", "remove_client", "list_clients", "issue_token", "revoke_token", "list_tokens", "list_device_codes", "approve_device", "deny_device" },
            operations.Select(operation => operation.Name).ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_ApproveDevice_GivesTheNextPollTokensAndPublishesTheUserCodeNeverAToken()
    {
        await using var instance = CreateWithDevices(out var provider, out _);
        var issued = provider.Devices!.Issue("start", "read");
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "approve_device", ("user_code", issued.UserCode.ToLowerInvariant()), ("account", "alice"));
        var poll = provider.Devices.Poll(issued.DeviceCode, "start");
        var listed = await RunAsync(instance, "list_device_codes");

        Assert.AreEqual(OAuth2DevicePollOutcome.Approved, poll.Outcome);
        Assert.AreEqual("alice", poll.Subject);
        var changes = Drain(subscription);
        CollectionAssert.AreEqual(new[] { $"written device/{issued.UserCode}", $"written device/{issued.UserCode}" }, changes.Select(change => $"{change.Change} {change.Name}").ToArray());
        Assert.IsFalse(changes.Any(change => change.ToString()!.Contains(issued.DeviceCode, StringComparison.Ordinal)));
        CollectionAssert.AreEqual(
            new[] { "device_codes[", $"user_code={issued.UserCode}", "client=start", "scope=read", "state=used", "account=alice", "]" },
            listed.Written);
        Assert.IsFalse(listed.Written.Any(line => line.Contains(issued.DeviceCode, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task RunOperationAsync_DenyDevice_GivesTheNextPollAccessDeniedAndPublishesTheUserCode()
    {
        await using var instance = CreateWithDevices(out var provider, out _);
        var issued = provider.Devices!.Issue("start", null);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "deny_device", ("user_code", issued.UserCode));

        Assert.AreEqual(OAuth2DevicePollOutcome.Denied, provider.Devices.Poll(issued.DeviceCode, "start").Outcome);
        var change = Drain(subscription).Single();
        Assert.AreEqual(StoreChange.Written, change.Change);
        Assert.AreEqual($"device/{issued.UserCode}", change.Name);
    }

    [TestMethod]
    public async Task RunOperationAsync_DecideDeviceUnknownOrDecidedTwice_IsRefusedWithoutNamingTheUserCode()
    {
        await using var instance = CreateWithDevices(out var provider, out _);
        var issued = provider.Devices!.Issue("start", null);
        await RunAsync(instance, "approve_device", ("user_code", issued.UserCode));

        var unknown = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "deny_device", ("user_code", "ZZZZ-ZZZZ")));
        var twice = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "approve_device", ("user_code", issued.UserCode)));

        Assert.AreEqual("There is no device code with that user code.", unknown.Message);
        Assert.AreEqual("The device code is no longer pending: it was decided, collected or expired.", twice.Message);
        Assert.DoesNotContain(issued.UserCode, twice.Message);
    }

    [TestMethod]
    public async Task ResetAsync_AProviderWithDevices_DropsTheDeviceCodes()
    {
        await using var instance = CreateWithDevices(out var provider, out _);
        provider.Devices!.Issue("start", null);

        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);

        Assert.IsEmpty(provider.Devices.List());
    }

    [TestMethod]
    public async Task RevokeRefreshToken_ByIdOrUnknownId_RefusesTheTokenPublishesDeletedAndRefusesTheUnknown()
    {
        await using var instance = CreateWithRefreshTokens(out var refreshTokens, out _);
        var issued = refreshTokens.Issue("start", "alice", null);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "revoke_refresh_token", ("id", issued.Id));
        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(instance, "revoke_refresh_token", ("id", "refresh-9")));

        var deleted = Drain(subscription).Single();
        Assert.AreEqual(StoreChange.Deleted, deleted.Change);
        Assert.AreEqual("client/start/refresh/refresh-1", deleted.Name);
        Assert.AreEqual("There is no refresh token with the id refresh-9.", refusal.Message);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, refreshTokens.Redeem(issued.Value, "start", null).Outcome);
    }

    [TestMethod]
    public async Task SnapshotAndRestore_AProviderWithRefreshTokens_GiveBackALiveOneThatRedeemsOnceAndHoldNoValue()
    {
        await using var instance = CreateWithRefreshTokens(out var refreshTokens, out var clock);
        var live = refreshTokens.Issue("start", "alice", "read");
        var noScope = refreshTokens.Issue("start", "bob", null);
        var spent = refreshTokens.Issue("start", "carol", null);
        refreshTokens.Redeem(spent.Value, "start", null);
        clock.Advance(TimeSpan.FromSeconds(10));
        var snapshot = await instance.Stores.TakeSnapshotAsync(OAuth2, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);

        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.IsGreaterThan(0, snapshot.ByteCount);
        var held = refreshTokens.Snapshot().RefreshTokens;
        Assert.AreEqual(86390, held[0].RemainingSeconds);
        Assert.DoesNotContain(live.Value, string.Join(' ', held.Select(token => token.ValueSha256)));
        Assert.AreEqual(OAuth2RefreshOutcome.Redeemed, refreshTokens.Redeem(live.Value, "start", null).Outcome);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, refreshTokens.Redeem(live.Value, "start", null).Outcome);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, refreshTokens.Redeem(spent.Value, "start", null).Outcome);
        Assert.AreEqual(OAuth2RefreshOutcome.Redeemed, refreshTokens.Redeem(noScope.Value, "start", null).Outcome);
    }

    private TestStoreInstance CreateWithRefreshTokens(out OAuth2RefreshTokenBook refreshTokens, out ManualTimeProvider clock)
    {
        clock = new ManualTimeProvider();
        var clients = new OAuth2ClientBook();
        clients.Add("start", "start-secret");
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());
        refreshTokens = new OAuth2RefreshTokenBook(clock, new CryptographicProviderRandom());
        var made = new OpenIdProviderHost(new ClientCredentialsTokenEndpoint(clients, tokens, 3600, refreshTokens: refreshTokens), tokens);
        return TestStoreInstance.Create(additionalStoresOverEvents: [events => OAuth2StoreRegistration.For(made, events)]);
    }

    [TestMethod]
    public async Task ResetAsync_AProviderWithRefreshTokens_PublishesTheirChangesAndSpendsEveryOne()
    {
        var clock = new ManualTimeProvider();
        var clients = new OAuth2ClientBook();
        clients.Add("start", "start-secret");
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());
        var refreshTokens = new OAuth2RefreshTokenBook(clock, new CryptographicProviderRandom());
        var made = new OpenIdProviderHost(new ClientCredentialsTokenEndpoint(clients, tokens, 3600, refreshTokens: refreshTokens), tokens);
        await using var instance = TestStoreInstance.Create(additionalStoresOverEvents: [events => OAuth2StoreRegistration.For(made, events)]);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var issued = refreshTokens.Issue("start", "alice", null);
        var written = Drain(subscription).Single();
        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);

        Assert.AreEqual(StoreChange.Written, written.Change);
        StringAssert.StartsWith(written.Name, "client/start/refresh/");
        Assert.DoesNotContain(issued.Value, written.Name);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, refreshTokens.Redeem(issued.Value, "start", null).Outcome);
    }

    [TestMethod]
    public async Task DescribeStores_AProviderWithCodes_PutsListCodesAfterTheTokenOperations()
    {
        await using var instance = CreateWithCodes(out _, out _);

        var operations = instance.Stores.DescribeStores().Single(store => store.Store == OAuth2).Operations;

        CollectionAssert.AreEqual(
            new[] { "add_client", "remove_client", "list_clients", "issue_token", "revoke_token", "list_tokens", "list_codes" },
            operations.Select(operation => operation.Name).ToArray());
        Assert.AreEqual(StoreOperationKind.List, operations.Last().Kind);
    }

    [TestMethod]
    public async Task RunOperationAsync_ListCodes_ListsEachCodeByIdAndStateNeverItsValue()
    {
        await using var instance = CreateWithCodes(out var provider, out var clock);
        var pending = provider.Codes!.Issue(BoundCode());
        var used = provider.Codes.Issue(BoundCode());
        provider.Codes.Redeem(used.Value, "start");
        clock.Advance(TimeSpan.FromSeconds(61));

        var listed = await RunAsync(instance, "list_codes");

        CollectionAssert.AreEqual(
            new[] { "codes[", "id=code-1", "client=start", "subject=alice", "scope=read", "state=expired", "id=code-2", "client=start", "subject=alice", "scope=read", "state=used", "]" },
            listed.Written);
        Assert.IsFalse(listed.Written.Any(line => line.Contains(pending.Value, StringComparison.Ordinal) || line.Contains(used.Value, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ResetAsync_AProviderWithCodes_RefusesACodeIssuedBeforeTheReset()
    {
        await using var instance = CreateWithCodes(out var provider, out _);
        var issued = provider.Codes!.Issue(BoundCode());

        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);

        Assert.AreEqual(OAuth2CodeRedemptionOutcome.NotRedeemable, provider.Codes.Redeem(issued.Value, "start").Outcome);
        Assert.IsEmpty(provider.Codes.List());
    }

    [TestMethod]
    public async Task SnapshotAndRestore_AProviderWithCodes_GiveBackACodeThatRedeemsOnceAndHoldNoValueOrVerifier()
    {
        await using var instance = CreateWithCodes(out var provider, out var clock);
        const string verifier = "plain-verifier-value-0123456789-abcdefghijklmnop";
        var issued = provider.Codes!.Issue(BoundCode() with { CodeChallenge = verifier, CodeChallengeMethod = "plain" });
        clock.Advance(TimeSpan.FromSeconds(10));
        var snapshot = await instance.Stores.TakeSnapshotAsync(OAuth2, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        var held = provider.Codes.Snapshot().Codes.Single();
        Assert.AreEqual(50, held.RemainingSeconds);
        Assert.DoesNotContain(issued.Value, held.ValueSha256);
        Assert.AreNotEqual(verifier, held.Issue.CodeChallenge);
        var redeemed = provider.Codes.Redeem(issued.Value, "start");
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Redeemed, redeemed.Outcome);
        Assert.IsTrue(Pkce(verifier, redeemed.Code!));
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Reused, provider.Codes.Redeem(issued.Value, "start").Outcome);
        Assert.AreEqual(StoreChange.Restored, Drain(subscription).First().Change);
    }

    [TestMethod]
    public async Task TakeSnapshotAsync_ACodeWithNoScope_CountsOnlyWhatItHolds()
    {
        await using var instance = CreateWithCodes(out var provider, out _);
        provider.Codes!.Issue(BoundCode() with { Scope = null });
        provider.Codes.Issue(BoundCode());

        var snapshot = await instance.Stores.TakeSnapshotAsync(OAuth2, TestContext.CancellationToken);

        Assert.IsGreaterThan(0, snapshot.ByteCount);
        Assert.IsNull(provider.Codes.List()[0].Scope);
    }

    [TestMethod]
    public async Task Events_CodeIssueAndUse_AreWrittenNamingTheClientAndCodeIdNeverTheValueOrChallenge()
    {
        await using var instance = CreateWithCodes(out var provider, out _);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var issued = provider.Codes!.Issue(BoundCode());
        provider.Codes.Redeem(issued.Value, "start");

        var changes = Drain(subscription);
        CollectionAssert.AreEqual(
            new[] { "written client/start/code/code-1", "written client/start/code/code-1" },
            changes.Select(change => $"{change.Change} {change.Name}").ToArray());
        Assert.IsFalse(changes.Any(change => change.ToString()!.Contains(issued.Value, StringComparison.Ordinal)
            || change.ToString()!.Contains(BoundCode().CodeChallenge, StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Publish_ATokenRequest_CarriesItsExchangeId()
    {
        await using var run = CreateServed();
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await run.PostAsync(21, "/oauth2/token", "grant_type=client_credentials", TestContext.CancellationToken);

        AssertChanges(subscription, "written client/start/token/token-1 21");
    }

    [TestMethod]
    public async Task Publish_AnAuthorizationCodeFlow_CarriesTheExchangeIdOfEachRequest()
    {
        await using var run = CreateServed();
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        const string verifier = "verifier-value-0123456789-abcdefghijklmnopqrstuvwxyz";
        var challenge = Surl.Jose.Base64Url.Encode(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)));

        var redirect = await run.SendAsync(
            31,
            $"GET /oauth2/authorize?response_type=code&client_id=start&redirect_uri={Uri.EscapeDataString(RedirectUri)}&code_challenge={challenge}&code_challenge_method=S256 HTTP/1.1\r\n"
            + "Host: x\r\nAuthorization: Basic YWxpY2U6cHc=\r\n\r\n",
            TestContext.CancellationToken);
        var redeem = $"grant_type=authorization_code&code={Found(redirect, "[?&]code=([^&\r]+)")}&redirect_uri={Uri.EscapeDataString(RedirectUri)}&code_verifier={verifier}";
        var tokens = await run.PostAsync(32, "/oauth2/token", redeem, TestContext.CancellationToken);
        var refresh = $"grant_type=refresh_token&refresh_token={Found(tokens, "\"refresh_token\":\"([^\"]+)\"")}";
        await run.PostAsync(33, "/oauth2/token", refresh, TestContext.CancellationToken);
        await run.PostAsync(34, "/oauth2/token", redeem, TestContext.CancellationToken);

        AssertChanges(
            subscription,
            "written client/start/code/code-1 31",
            "written client/start/code/code-1 32",
            "written client/start/token/token-1 32",
            "written client/start/refresh/refresh-1 32",
            "deleted client/start/refresh/refresh-1 33",
            "written client/start/token/token-2 33",
            "written client/start/refresh/refresh-2 33",
            "deleted client/start/token/token-1 34");
    }

    [TestMethod]
    public async Task Publish_ADeviceCodeFlow_CarriesTheExchangeIdOfEachRequestAndNoneForTheTestsApproval()
    {
        await using var run = CreateServed();
        await using var subscription = run.Instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var authorized = await run.PostAsync(41, "/oauth2/device", "scope=read", TestContext.CancellationToken);
        await RunAsync(run.Instance, "approve_device", ("user_code", Found(authorized, "\"user_code\":\"([^\"]+)\"")), ("account", "alice"));
        var poll = $"grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Adevice_code&device_code={Found(authorized, "\"device_code\":\"([^\"]+)\"")}";
        await run.PostAsync(42, "/oauth2/token", poll, TestContext.CancellationToken);

        var userCode = Found(authorized, "\"user_code\":\"([^\"]+)\"");
        AssertChanges(
            subscription,
            $"written device/{userCode} 41",
            $"written device/{userCode} ",
            $"written device/{userCode} 42",
            "written client/start/token/token-1 42",
            "written client/start/refresh/refresh-1 42");
    }

    private const string RedirectUri = "https://app.example/cb";

    private static string Found(string text, string pattern) => System.Text.RegularExpressions.Regex.Match(text, pattern).Groups[1].Value;

    private static void AssertChanges(SurlEventSubscription subscription, params string[] expected) =>
        Assert.AreEqual(
            string.Join('\n', expected),
            string.Join('\n', Drain(subscription).Select(change => $"{change.Change} {change.Name} {change.ExchangeId}")));

    private sealed class OneUser : IOAuth2UserDirectory
    {
        public OAuth2User? Authenticate(string account, string password) => new(account, new Dictionary<string, string>());
    }

    // A provider serving every grant, behind an HTTP server over in-memory connections.
    private static ServedProvider CreateServed()
    {
        var clock = TimeProvider.System;
        var random = new CryptographicProviderRandom();
        var clients = new OAuth2ClientBook();
        clients.Add("start", "start-secret");
        clients.AddRedirectUri("start", RedirectUri);
        var tokens = new OAuth2TokenBook(clock, random);
        var codes = new OAuth2CodeBook(clock, random);
        var devices = new OAuth2DeviceCodeBook(clock, random);
        var endpoint = new ClientCredentialsTokenEndpoint(
            clients, tokens, 3600, codes: codes, idTokenIssuer: new OAuth2JwtIssuer(clock, random), devices: devices, refreshTokens: new OAuth2RefreshTokenBook(clock, random));
        var provider = new OpenIdProviderHost(
            endpoint,
            tokens,
            authorization: new OAuth2AuthorizationEndpoint(clients, codes, new OneUser(), clock),
            device: new OAuth2DeviceAuthorizationEndpoint(clients, devices));
        var files = new Surl.Content.InMemoryContentFileSystem(clock);
        var content = new Surl.Content.ContentStore(Surl.Content.InMemoryContentFileSystem.RootPath, files, Surl.Content.ContentExposureOptions.ServeEverythingInsideTheRoot);
        var server = new Surl.Protocol.Http.HttpProtocolServer(content, new AnonymousAuthenticationPolicy()) { OpenIdProvider = provider };

        return new ServedProvider(TestStoreInstance.Create(additionalStoresOverEvents: [events => OAuth2StoreRegistration.For(provider, events)]), server);
    }

    private sealed record ServedProvider(TestStoreInstance Instance, Surl.Protocol.Http.HttpProtocolServer Server) : IAsyncDisposable
    {
        public Task<string> PostAsync(long exchangeId, string path, string form, CancellationToken cancellationToken) =>
            SendAsync(
                exchangeId,
                $"POST {path} HTTP/1.1\r\nHost: x\r\nAuthorization: Basic c3RhcnQ6c3RhcnQtc2VjcmV0\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: {form.Length}\r\n\r\n{form}",
                cancellationToken);

        public async Task<string> SendAsync(long exchangeId, string request, CancellationToken cancellationToken)
        {
            var connection = new InMemoryConnection([System.Text.Encoding.ASCII.GetBytes(request)]);
            var context = new ExchangeContext(
                exchangeId, new ListenUrl("http", "127.0.0.1", 80), connection.LocalEndPoint, connection.RemoteEndPoint, new RecordingExchangeLog(), TimeProvider.System, cancellationToken);
            await Server.ServeAsync(connection, context);

            return System.Text.Encoding.Latin1.GetString(connection.WrittenBytes);
        }

        public ValueTask DisposeAsync() => Instance.DisposeAsync();
    }

    private static bool Pkce(string verifier, OAuth2CodeIssue bound) =>
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(Surl.Jose.Base64Url.Encode(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)))),
            System.Text.Encoding.ASCII.GetBytes(bound.CodeChallenge));

    private static OAuth2CodeIssue BoundCode() =>
        new("start", "https://app.example/cb", "alice", "read", "challenge-value-0123456789-abcdefghijklmnopqrstuvwxyz", "S256", null, DateTimeOffset.UnixEpoch, new Dictionary<string, string>());

    private sealed class NoUsers : IOAuth2UserDirectory
    {
        public OAuth2User? Authenticate(string account, string password) => null;
    }

    private TestStoreInstance CreateWithCodes(out OpenIdProviderHost provider, out ManualTimeProvider clock)
    {
        clock = new ManualTimeProvider();
        var clients = new OAuth2ClientBook();
        clients.Add("start", "start-secret");
        clients.KeepAsStarted();
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());
        var codes = new OAuth2CodeBook(clock, new CryptographicProviderRandom());
        var made = new OpenIdProviderHost(
            new ClientCredentialsTokenEndpoint(clients, tokens, 3600),
            tokens,
            authorization: new OAuth2AuthorizationEndpoint(clients, codes, new NoUsers(), clock));
        provider = made;

        return TestStoreInstance.Create(additionalStoresOverEvents: [events => OAuth2StoreRegistration.For(made, events)]);
    }

    private TestStoreInstance CreateWithDevices(out OpenIdProviderHost provider, out ManualTimeProvider clock)
    {
        clock = new ManualTimeProvider();
        var clients = new OAuth2ClientBook();
        clients.Add("start", "start-secret");
        clients.KeepAsStarted();
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());
        var devices = new OAuth2DeviceCodeBook(clock, new CryptographicProviderRandom());
        var made = new OpenIdProviderHost(
            new ClientCredentialsTokenEndpoint(clients, tokens, 3600, devices: devices),
            tokens,
            device: new OAuth2DeviceAuthorizationEndpoint(clients, devices));
        provider = made;

        return TestStoreInstance.Create(additionalStoresOverEvents: [events => OAuth2StoreRegistration.For(made, events)]);
    }
    private TestStoreInstance Create(out OpenIdProviderHost provider, out ManualTimeProvider clock)
    {
        clock = new ManualTimeProvider();
        var clients = new OAuth2ClientBook();
        clients.Add("start", "start-secret");
        clients.KeepAsStarted();
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());
        var made = new OpenIdProviderHost(new ClientCredentialsTokenEndpoint(clients, tokens, 3600), tokens);
        provider = made;

        return TestStoreInstance.Create(additionalStoresOverEvents: [events => OAuth2StoreRegistration.For(made, events)]);
    }

    private async Task<TestStoreResultWriter> RunAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given)
    {
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(
            OAuth2,
            operation,
            given.ToDictionary(
                pair => pair.Name,
                pair => pair.Value is long number ? StoreArgumentValue.Integer(number) : StoreArgumentValue.Text((string)pair.Value),
                StringComparer.Ordinal),
            writer,
            TestContext.CancellationToken);
        return writer;
    }

    private static List<StoreChangedEvent> Drain(SurlEventSubscription subscription)
    {
        List<StoreChangedEvent> changes = [];
        while (subscription.TryRead(out var published))
        {
            changes.Add((StoreChangedEvent)published!);
        }

        return changes;
    }
}
