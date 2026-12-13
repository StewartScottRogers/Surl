using System.Net;
using Surl.Authentication;
using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ws;
using Surl.Quic;

namespace Surl.Composition;

/// <summary>
/// What <c>--ws-extended-connect</c> adds beyond the <c>ws</c> server's flag (ADR-0227 decision 3, BL-2782): the <c>wss</c> ALPN offer under
/// <c>h2</c> and the HTTP/3 listener's WebSocket handler under <c>h3</c>.
/// </summary>
[TestClass]
public sealed class WebSocketExtendedConnectCompositionTests
{
    private static SurlCommandLine Parse(params string[] arguments) => StartTestSeams.Parse(arguments);

    [TestMethod]
    public void MarkWssListenUrlsToOfferHttp2_WithH2_MarksEveryWssListenUrlAndNoOther()
    {
        var commandLine = Parse("--ws-extended-connect", "h2", "wss://127.0.0.1:0/", "ws://127.0.0.1:0/", "https://127.0.0.1:0/");

        var marked = WebSocketExtendedConnectComposition.MarkWssListenUrlsToOfferHttp2(commandLine);

        CollectionAssert.AreEqual(
            new[] { ("wss", true), ("ws", false), ("https", false) },
            marked.ListenUrls.Select(listenUrl => (listenUrl.Scheme, listenUrl.OffersHttp2)).ToArray());
    }

    [TestMethod]
    [DataRow(new string[0])]
    [DataRow(new[] { "h3" })]
    public void MarkWssListenUrlsToOfferHttp2_WithoutH2_LeavesTheCommandLineAsItWas(string[] versions)
    {
        var commandLine = Parse("wss://127.0.0.1:0/") with { WsExtendedConnect = versions };

        var marked = WebSocketExtendedConnectComposition.MarkWssListenUrlsToOfferHttp2(commandLine);

        Assert.AreSame(commandLine, marked);
        Assert.IsFalse(marked.ListenUrls.Single().OffersHttp2);
    }

    [TestMethod]
    public void MarkWssListenUrlsToOfferHttp2_ANullCommandLine_IsAnArgumentNullException() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => WebSocketExtendedConnectComposition.MarkWssListenUrlsToOfferHttp2(null!));

    [TestMethod]
    public void ComposeHttp3HandlerFactory_WithoutH3_IsNull()
    {
        var services = Services(["h2"]);

        Assert.IsNull(WebSocketExtendedConnectComposition.ComposeHttp3HandlerFactory(services));
    }

    [TestMethod]
    public void ComposeHttp3HandlerFactory_WithH3_MakesAWebSocketHandlerForEachConnection()
    {
        var services = Services(["h3"]);
        var context = new ExchangeContext(
            1,
            new ListenUrl("https", "127.0.0.1", 1),
            new IPEndPoint(IPAddress.Loopback, 1),
            new IPEndPoint(IPAddress.Loopback, 2),
            new RecordingExchangeLog(),
            TimeProvider.System,
            TestContext.CancellationToken);
        var session = new AnonymousAuthenticationPolicy().StartHttpConnection(null);

        var factory = WebSocketExtendedConnectComposition.ComposeHttp3HandlerFactory(services);
        var first = factory!(context, session);
        var second = factory(context, session);

        Assert.IsInstanceOfType<WebSocketHttp3ExtendedConnectHandler>(first);
        Assert.AreEqual("websocket", first.Protocol);
        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void ComposeHttp3ProtocolServer_WithAWebSocketFactory_GivesTheHttp3ServerThatFactory()
    {
        var services = Services(["h3"]);
        var factory = WebSocketExtendedConnectComposition.ComposeHttp3HandlerFactory(services);
        using var key = System.Security.Cryptography.ECDsa.Create();

        var server = SurlServerComposition.ComposeHttp3ProtocolServer(
            new SurlCommandLine(),
            services.GetStore<ContentStore>(),
            services.AuthenticationPolicyFor("https"),
            new QuicServerCertificate([new byte[] { 1 }], key),
            [],
            TimeProvider.System,
            null,
            null,
            null,
            null,
            webSocketHttp3Handler: factory);

        Assert.AreSame(factory, Assert.ContainsSingle(server.ExtendedConnectHandlerFactories!));
    }

    [TestMethod]
    public void ComposeHttp3ProtocolServer_WithoutAWebSocketFactory_GivesTheHttp3ServerNone()
    {
        var services = Services([]);
        using var key = System.Security.Cryptography.ECDsa.Create();

        var server = SurlServerComposition.ComposeHttp3ProtocolServer(
            new SurlCommandLine(),
            services.GetStore<ContentStore>(),
            services.AuthenticationPolicyFor("https"),
            new QuicServerCertificate([new byte[] { 1 }], key),
            [],
            TimeProvider.System,
            null,
            null,
            null,
            null);

        Assert.IsNull(server.ExtendedConnectHandlerFactories);
    }

    public TestContext TestContext { get; set; } = null!;

    private static ComposedProtocolServices Services(IReadOnlyList<string> versions)
    {
        var unserved = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System), TimeProvider.System);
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
            echoesWebSocketMessages: true,
            advertisesHttp3: false)
        {
            AuthenticationPolicyForScheme = new SchemeAuthenticationPolicies(policy, TimeProvider.System).For,
            WebSocketExtendedConnect = versions,
        };
    }
}
