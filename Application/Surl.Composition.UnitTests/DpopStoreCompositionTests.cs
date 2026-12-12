using System.Text.Json;
using Surl.Authentication;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Core;
using Surl.Dpop;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// The <c>dpop</c> store (ADR-0223 decision 7, BL-2889 and BL-2823): <c>read_state</c>, <c>list_proofs</c>, <c>forget_proof</c>, <c>rotate_nonce</c> and
/// <c>clear</c>; a reset empties the replay set and starts the nonces over; a snapshot keeps the set, the nonces and the stream positions.
/// </summary>
[TestClass]
public sealed class DpopStoreCompositionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ResetAsync_AfterAJtiWasRemembered_ForgetsItAndPublishesReset()
    {
        var (requirement, events, store) = Compose();
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now);

        await store.ResetAsync(TestContext.CancellationToken);

        Assert.AreEqual(new StoreName("dpop"), store.Name);
        Assert.AreEqual(DpopReplayOutcome.Remembered, requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now));
        var change = (StoreChangedEvent)events.Events.Single();
        Assert.AreEqual((StoreChangeName)StoreChange.Reset, change.Change);
    }

    [TestMethod]
    public async Task RestoreAsync_AfterTheSetChanged_BringsTheSnapshotsProofsBackAndPublishesRestored()
    {
        var (requirement, events, store) = Compose();
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now, "thumb-1");
        var snapshot = await store.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        requirement.ReplaySet.Clear();
        requirement.ReplaySet.TryRemember("jti-2", Now.AddMinutes(5), Now);

        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(64, snapshot.ByteCount);
        var kept = requirement.ReplaySet.Entries().Single();
        Assert.AreEqual("thumb-1", kept.Thumbprint);
        Assert.AreEqual(DpopReplayOutcome.AlreadySeen, requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now));
        var change = (StoreChangedEvent)events.Events.Single();
        Assert.AreEqual((StoreChangeName)StoreChange.Restored, change.Change);
    }

    [TestMethod]
    public async Task ResetAsync_WithNonces_DropsTheCurrentNonceAndStartsTheStreamOver()
    {
        var (requirement, _, store) = ComposeWithNonces(7);
        var first = requirement.Nonces!.Current(DpopNonceLabel.ResourceServer);
        requirement.Nonces.Rotate(DpopNonceLabel.ResourceServer);
        var second = requirement.Nonces.Current(DpopNonceLabel.ResourceServer);

        await store.ResetAsync(TestContext.CancellationToken);

        Assert.AreNotEqual(first, second);
        Assert.IsFalse(requirement.Nonces.IsCurrent(DpopNonceLabel.ResourceServer, second));
        Assert.AreEqual(0, requirement.Nonces.IssuedCount);
        Assert.AreEqual(first, requirement.Nonces.Current(DpopNonceLabel.ResourceServer));
    }

    [TestMethod]
    public async Task RestoreAsync_WithNonces_BringsBackTheCurrentNonceAndTheStreamPosition()
    {
        var (requirement, _, store) = ComposeWithNonces(7);
        var first = requirement.Nonces!.Current(DpopNonceLabel.ResourceServer);
        var snapshot = await store.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        requirement.Nonces.Rotate(DpopNonceLabel.ResourceServer);
        var second = requirement.Nonces.Current(DpopNonceLabel.ResourceServer);
        await store.ResetAsync(TestContext.CancellationToken);

        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.IsTrue(requirement.Nonces.IsCurrent(DpopNonceLabel.ResourceServer, first));
        requirement.Nonces.Rotate(DpopNonceLabel.ResourceServer);
        Assert.AreEqual(second, requirement.Nonces.Current(DpopNonceLabel.ResourceServer));
    }

    [TestMethod]
    public void Operations_AreTheFiveAdr0223Names()
    {
        var (_, _, store) = Compose();

        CollectionAssert.AreEqual(
            new[] { "read_state", "list_proofs", "forget_proof", "rotate_nonce", "clear" },
            store.Operations.Select(operation => operation.Name).ToArray());
    }

    [TestMethod]
    public async Task ReadState_WithNonceOptions_ReportsThemAndHoldsNoNonce()
    {
        var (requirement, _, store) = ComposeWithNonces(7, 120);
        var nonce = requirement.Nonces!.Current(DpopNonceLabel.ResourceServer);
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now);

        var state = await RunAsync(store, "read_state");

        Assert.IsTrue(state.GetProperty("nonces_on").GetBoolean());
        Assert.AreEqual(120, state.GetProperty("nonce_lifetime_seconds").GetInt64());
        Assert.AreEqual(300, state.GetProperty("iat_window_seconds").GetInt64());
        Assert.AreEqual("ES256 PS256 RS256", state.GetProperty("algorithms").GetString());
        Assert.AreEqual(1, state.GetProperty("proofs_remembered").GetInt64());
        Assert.AreEqual(1, state.GetProperty("nonces_issued").GetInt64());
        Assert.DoesNotContain(nonce, state.GetRawText(), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ReadState_WithoutNonces_SaysTheyAreOff()
    {
        var (_, _, store) = Compose();

        var state = await RunAsync(store, "read_state");

        Assert.IsFalse(state.GetProperty("nonces_on").GetBoolean());
        Assert.AreEqual(0, state.GetProperty("nonce_lifetime_seconds").GetInt64());
        Assert.AreEqual(0, state.GetProperty("nonces_issued").GetInt64());
    }

    [TestMethod]
    public async Task ListProofs_AfterTwoProofs_ListsTheirHashesOldestFirstWithExpiryAndThumbprintAndNoJti()
    {
        var (requirement, _, store) = Compose();
        requirement.ReplaySet.TryRemember("secret-jti-b", Now.AddMinutes(5), Now, "thumb-b");
        requirement.ReplaySet.TryRemember("secret-jti-a", Now.AddMinutes(6), Now, "thumb-a");

        var listed = await RunAsync(store, "list_proofs");

        Assert.AreEqual(2, listed.GetProperty("count").GetInt64());
        var proofs = listed.GetProperty("proofs").EnumerateArray().ToArray();
        CollectionAssert.AreEqual(new[] { "thumb-b", "thumb-a" }, proofs.Select(proof => proof.GetProperty("thumbprint").GetString()).ToArray());
        Assert.AreEqual(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("secret-jti-b"u8)), proofs[0].GetProperty("jti_hash").GetString());
        Assert.AreEqual(Now.AddMinutes(5).ToString("O", System.Globalization.CultureInfo.InvariantCulture), proofs[0].GetProperty("expires_at").GetString());
        Assert.DoesNotContain("secret-jti", listed.GetRawText(), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ForgetProof_ARememberedHash_FreesItAndPublishesDeletedNamedForTheCount()
    {
        var (requirement, events, store) = Compose();
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now);
        requirement.ReplaySet.TryRemember("jti-2", Now.AddMinutes(5), Now);

        await RunAsync(store, "forget_proof", ("jti_hash", requirement.ReplaySet.Entries()[0].JtiHash.ToLowerInvariant()));

        Assert.AreEqual(DpopReplayOutcome.Remembered, requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now));
        var change = (StoreChangedEvent)events.Events.Single();
        Assert.AreEqual((StoreChangeName)StoreChange.Deleted, change.Change);
        Assert.AreEqual("proofs/1", change.Name);
        Assert.AreEqual(new StoreName("dpop"), change.Store);
    }

    [TestMethod]
    public async Task ForgetProof_ABadOrUnknownHash_IsRefusedInFixedWords()
    {
        var (_, _, store) = Compose();

        var unknown = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "forget_proof", ("jti_hash", new string('A', 64))));
        var tooShort = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "forget_proof", ("jti_hash", "ABCD")));
        var notHex = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "forget_proof", ("jti_hash", new string('Z', 64))));

        Assert.AreEqual("That proof is not remembered.", unknown.Message);
        Assert.AreEqual("jti_hash must be 64 hexadecimal digits.", tooShort.Message);
        Assert.AreEqual("jti_hash must be 64 hexadecimal digits.", notHex.Message);
    }

    [TestMethod]
    public async Task RotateNonce_WithNonces_EndsTheCurrentNonce()
    {
        var (requirement, _, store) = ComposeWithNonces(7);
        var nonce = requirement.Nonces!.Current(DpopNonceLabel.ResourceServer);

        await RunAsync(store, "rotate_nonce");

        Assert.IsFalse(requirement.Nonces.IsCurrent(DpopNonceLabel.ResourceServer, nonce));
    }

    [TestMethod]
    public async Task RotateNonce_WithoutNonces_IsRefused()
    {
        var (_, _, store) = Compose();

        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "rotate_nonce"));

        Assert.AreEqual("Nonces are off, so there is no nonce to end.", refused.Message);
    }

    [TestMethod]
    public async Task Clear_AfterAProof_EmptiesTheSetAndPublishesReset()
    {
        var (requirement, events, store) = Compose();
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now);

        await RunAsync(store, "clear");

        Assert.AreEqual(0, requirement.ReplaySet.Count);
        Assert.AreEqual((StoreChangeName)StoreChange.Reset, ((StoreChangedEvent)events.Events.Single()).Change);
    }

    [TestMethod]
    public async Task Operations_ACancelledToken_Throws()
    {
        var (_, _, store) = Compose();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var operation = store.Operations.Single(candidate => candidate.Name == "clear");

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => operation.RunAsync(StoreArgumentValues.Check(operation, new Dictionary<string, StoreArgumentValue>()), new JsonStoreResultWriter(new Utf8JsonWriter(Stream.Null)), cancelled.Token));
    }

    private async Task<JsonElement> RunAsync(ISurlStore store, string operation, params (string Name, string Value)[] given)
    {
        var chosen = store.Operations.Single(candidate => candidate.Name == operation);
        var values = StoreArgumentValues.Check(chosen, given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text(pair.Value)));
        using var stream = new MemoryStream();
        await using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            await chosen.RunAsync(values, new JsonStoreResultWriter(json), TestContext.CancellationToken);
            json.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());

        return document.RootElement.Clone();
    }

    private static (DpopRequirement Requirement, RecordingSurlEventPublisher Events, ISurlStore Store) ComposeWithNonces(long seed, int lifetimeSeconds = 300)
    {
        var requirement = new DpopRequirement(TimeProvider.System, new DpopProofPolicy(), new DpopReplaySet(), new DpopNonceSource(new SeededDpopRandom(seed), TimeProvider.System, lifetimeSeconds));
        var events = new RecordingSurlEventPublisher();

        return (requirement, events, DpopComposition.ComposeStore(requirement, events));
    }
    [TestMethod]
    public void ControlledDpop_WithoutTheRequirement_HoldsNoStore()
    {
        var services = ComposeServices(null);

        Assert.IsEmpty(SurlServerComposition.ControlledDpop(services, new SurlEventStream(TimeProvider.System)));
    }

    [TestMethod]
    public async Task ControlledDpop_WithTheRequirement_HoldsTheDpopStoreOverItsReplaySet()
    {
        var requirement = new DpopRequirement(TimeProvider.System, new DpopProofPolicy(), new DpopReplaySet());
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now);

        var store = SurlServerComposition.ControlledDpop(ComposeServices(requirement), new SurlEventStream(TimeProvider.System)).Single();
        await store.ResetAsync(TestContext.CancellationToken);

        Assert.AreEqual(new StoreName("dpop"), store.Name);
        Assert.AreSame(requirement.ReplaySet, store.Instance);
        Assert.AreEqual(0, requirement.ReplaySet.Count);
    }

    private static ComposedProtocolServices ComposeServices(DpopRequirement? requirement)
    {
        var unserved = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System), TimeProvider.System);
        var policy = new AuthenticationPolicy(
            new AuthenticationSettings(new AccountBook([]), true, AllowPlaintextAuthentication: false, AuthenticationMethods.DefaultAccepted),
            [],
            TimeProvider.System);

        return new ComposedProtocolServices(
            unserved.GetStore<Surl.Content.ContentStore>(),
            ServiceState.Of(unserved.GetStore<MessageBus.MessageBus>(), unserved.GetStore<Surl.MailStore.MailboxStore>(), unserved.GetStore<Surl.Protocol.Ldap.LdapProtocolServer>(), unserved.ObjectMetadataIndex),
            policy,
            TimeProvider.System,
            unserved.SshHostKeys,
            unserved.SshAlgorithms,
            isTlsUpgradeAvailable: false,
            echoesWebSocketMessages: false,
            advertisesHttp3: false)
        {
            AuthenticationPolicyForScheme = new SchemeAuthenticationPolicies(policy, TimeProvider.System).For,
            Dpop = requirement,
        };
    }

    private static (DpopRequirement Requirement, RecordingSurlEventPublisher Events, ISurlStore Store) Compose()
    {
        var requirement = new DpopRequirement(TimeProvider.System, new DpopProofPolicy(), new DpopReplaySet());
        var events = new RecordingSurlEventPublisher();

        return (requirement, events, DpopComposition.ComposeStore(requirement, events));
    }
}
