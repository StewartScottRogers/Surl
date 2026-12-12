using Surl.Authentication;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>The <c>otlp</c> store is held only by an instance whose services carry the receiver's telemetry (ADR-0212 decision 6, BL-2645).</summary>
[TestClass]
public sealed class OtlpStoreCompositionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ControlledOtlp_WithoutTelemetry_HoldsNoStore()
    {
        var services = ComposeServices(null);

        Assert.IsEmpty(SurlServerComposition.ControlledOtlp(services, new SurlEventStream(TimeProvider.System)));
    }

    [TestMethod]
    public async Task ControlledOtlp_WithTelemetry_HoldsTheOtlpStoreOverIt()
    {
        var events = new SurlEventStream(TimeProvider.System);
        var telemetry = new OtlpTelemetryStore(TimeProvider.System, events);
        var services = ComposeServices(telemetry);

        var store = SurlServerComposition.ControlledOtlp(services, events).Single();

        Assert.AreEqual(new StoreName("otlp"), store.Name);
        CollectionAssert.Contains(store.Operations.Select(operation => operation.Name).ToArray(), "read_spans");
        await store.ResetAsync(TestContext.CancellationToken);
    }

    private static ComposedProtocolServices ComposeServices(OtlpTelemetryStore? telemetry)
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
            Otlp = telemetry,
        };
    }
}
