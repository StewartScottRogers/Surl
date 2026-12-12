using System.Security.Cryptography;
using Surl.Authentication;
using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;
using Surl.WebDav;

namespace Surl.Composition;

/// <summary>The one <c>WebDavState</c> of an instance reaching the HTTP server, the HTTP/3 server and the store (ADR-0213 decision 7, BL-2857).</summary>
[TestClass]
public sealed class WebDavSharedStateCompositionTests
{
    private static readonly IReadOnlyList<ProtocolServerRegistration> HttpRegistration =
        [ProtocolServerRegistrations.Original.First(registration => registration.Schemes.Contains("http"))];

    [TestMethod]
    public void RegisterWebDavState_WithWebDav_RegistersTheStateTheServicesHold()
    {
        var services = ComposeServices(webDav: true);

        var registered = services.RegisterWebDavState();

        Assert.IsNotNull(services.WebDavState);
        Assert.AreSame(services.WebDavState, registered);
        Assert.AreSame(services.WebDavState, services.GetStore<WebDavState>());
    }

    [TestMethod]
    public void WebDavState_WithoutWebDav_IsNull() => Assert.IsNull(ComposeServices(webDav: false).WebDavState);

    [TestMethod]
    public void ComposeProtocolServers_WithWebDav_GivesTheHttpServerTheStoresState()
    {
        var services = ComposeServices(webDav: true);

        var servers = SurlServerComposition.ComposeProtocolServers(HttpRegistration, services);

        Assert.AreSame(services.WebDavState, servers.OfType<HttpProtocolServer>().Single().WebDavState);
    }

    [TestMethod]
    public void ComposeProtocolServers_WithoutWebDav_GivesTheHttpServerNoState()
    {
        var servers = SurlServerComposition.ComposeProtocolServers(HttpRegistration, ComposeServices(webDav: false));

        Assert.IsNull(servers.OfType<HttpProtocolServer>().Single().WebDavState);
    }

    [TestMethod]
    public void ComposeHttp3ProtocolServer_WithAState_GivesTheHttp3ServerThatState()
    {
        var services = ComposeServices(webDav: true);
        using var key = ECDsa.Create();

        var server = SurlServerComposition.ComposeHttp3ProtocolServer(
            new SurlCommandLine(),
            services.GetStore<ContentStore>(),
            services.AuthenticationPolicyFor("https"),
            new QuicServerCertificate([new byte[] { 1 }], key),
            [],
            TimeProvider.System,
            null,
            null,
            services.WebDav,
            null,
            webDavState: services.WebDavState);

        Assert.AreSame(services.WebDavState, server.WebDavState);
    }

    private static ComposedProtocolServices ComposeServices(bool webDav)
    {
        var commandLine = new SurlCommandLine { WebDav = webDav };
        var state = WebDavComposition.ComposeState(commandLine, TimeProvider.System, _ => CryptographicIdentifierRandom.Instance);
        var unserved = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(commandLine, TimeProvider.System), TimeProvider.System);
        var policy = new AuthenticationPolicy(
            new AuthenticationSettings(new AccountBook([]), true, AllowPlaintextAuthentication: false, AuthenticationMethods.DefaultAccepted),
            [],
            TimeProvider.System);

        return new ComposedProtocolServices(
            unserved.GetStore<ContentStore>(),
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
            WebDavState = state,
            WebDav = WebDavComposition.Compose(commandLine, unserved.GetStore<ContentStore>(), state),
        };
    }
}
