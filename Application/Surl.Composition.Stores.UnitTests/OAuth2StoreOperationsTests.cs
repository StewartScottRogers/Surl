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
