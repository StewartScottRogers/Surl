using Surl.Authentication;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Core;
using Surl.Dpop;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>The <c>dpop</c> store forgets the remembered <c>jti</c> values on reset and restore (ADR-0223 decision 7, BL-2889).</summary>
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
    public async Task RestoreAsync_AfterAJtiWasRemembered_ForgetsItAndPublishesRestored()
    {
        var (requirement, events, store) = Compose();
        var snapshot = await store.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        requirement.ReplaySet.TryRemember("jti-1", Now.AddMinutes(5), Now);

        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(0, snapshot.ByteCount);
        Assert.AreEqual(0, requirement.ReplaySet.Count);
        var change = (StoreChangedEvent)events.Events.Single();
        Assert.AreEqual((StoreChangeName)StoreChange.Restored, change.Change);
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
