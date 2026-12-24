using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>What the proxy answers a request it refuses, over an in-memory HTTP/3 client (ADR-0216 decision 3), and the events that go with it.</summary>
[TestClass]
public sealed class MasqueRefusalTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [DataRow("http", "127.0.0.1:18050", "/.well-known/masque/udp/h/1/", "400")]
    [DataRow("https", "127.0.0.1:18050", "/index.html", "404")]
    [DataRow("https", "127.0.0.1:18050", "/.well-known/masque/udp/h/70000/", "400")]
    [DataRow("https", "127.0.0.1:18050", "/.well-known/masque/ip/*/*/", "400")]
    public async Task Connect_Refused_AnswersWithNoBodyAndIsPublishedAsRefused(string? scheme, string? authority, string path, string status)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);

        client.Send(0, UnitTestMasque.Connect(client, path, scheme: scheme, authority: authority), fin: true);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin && server.Tunnels.Count > 0, Token);

        var response = client.Response(0);
        Assert.AreEqual(status, response.Status);
        Assert.IsEmpty(response.Body);
        Assert.IsEmpty(server.Origin.Requests, "No flow is opened for a refused request.");
        var refused = server.Tunnels.Single();
        Assert.AreEqual(MasqueTunnelEvent.Refused, refused.State);
        Assert.AreEqual(MasqueTunnelEvent.ConnectUdp, refused.TunnelKind);
        Assert.AreEqual(0, refused.DatagramsFromClient);
    }

    [TestMethod]
    public async Task Connect_MalformedVariable_IsRefusedWithProxyStatusNamingTheRequestError()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectAsync(client, Token, "/.well-known/masque/udp/h/0/");

        Assert.AreEqual("400", response.Status);
        CollectionAssert.Contains(response.RegularFields, "proxy-status: surl; error=http_request_error");
    }

    [TestMethod]
    public async Task Connect_LoginMissing_Is407WithProxyAuthenticateAndNoProxyStatusAndTheTargetIsNotNamed()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication());

        var response = await UnitTestMasque.ConnectAsync(client, Token, "/nowhere");
        await UnitTestMasque.UntilAsync(client, () => server.Tunnels.Count > 0, Token);

        Assert.AreEqual("407", response.Status);
        CollectionAssert.Contains(response.RegularFields, "proxy-authenticate: Basic realm=\"surl\"");
        Assert.IsFalse(response.RegularFields.Any(field => field.StartsWith("proxy-status", StringComparison.Ordinal)));
        Assert.AreEqual(string.Empty, server.Tunnels.Single().Target);
    }

    [TestMethod]
    public async Task Connect_WrongPasswordUnderSurlsOwnPolicy_Is407WithTheChallengeAsAMissingLoginIs()
    {
        var events = new RecordingSurlEventPublisher();
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: UnitTestRealAuthentication.ForAlice(events));

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", UnitTestRealAuthentication.WrongPassword));

        Assert.AreEqual("407", response.Status);
        CollectionAssert.Contains(response.RegularFields, "proxy-authenticate: Basic realm=\"surl\", charset=\"UTF-8\"");
        Assert.IsFalse(response.RegularFields.Any(field => field.StartsWith("proxy-status", StringComparison.Ordinal)));
        Assert.IsEmpty(server.Origin.Requests);
        Assert.IsFalse(events.Events.OfType<LoginJudgedEvent>().Single().IsAccepted);
    }

    [TestMethod]
    public async Task Connect_LoginThePolicyForbids_Is403WithNoProxyStatus()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication());

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", UnitTestScriptedAuthentication.ForbiddenAuthorization));

        Assert.AreEqual("403", response.Status);
        Assert.IsFalse(response.RegularFields.Any(field => field.StartsWith("proxy-status", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Connect_GoodCredentials_OpensTheTunnel()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication());

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", UnitTestScriptedAuthentication.GoodAuthorization));

        Assert.AreEqual("200", response.Status);
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.NotAllowed, "403", "destination_ip_prohibited")]
    [DataRow(OriginConnectionFailure.HostNotFound, "502", "destination_not_found")]
    [DataRow(OriginConnectionFailure.Unreachable, "502", "destination_ip_unroutable")]
    [DataRow(OriginConnectionFailure.TimedOut, "504", "connection_timeout")]
    public async Task Connect_SeamRefusesTheFlow_AnswersItsStatusWithProxyStatusAndNoBody(OriginConnectionFailure failure, string status, string errorType)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var connector = new InMemoryUdpOriginConnector().Refuse("127.0.0.1", 5353, failure);
        var server = await UnitTestMasque.StartAsync(client, Token, connector);

        var response = await UnitTestMasque.ConnectAsync(client, Token);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin && server.Tunnels.Count > 0, Token);

        Assert.AreEqual(status, response.Status);
        CollectionAssert.Contains(response.RegularFields, $"proxy-status: surl; error={errorType}");
        Assert.IsEmpty(client.Response(0).Body);
        var refused = server.Tunnels.Single();
        Assert.AreEqual(MasqueTunnelEvent.Refused, refused.State);
        Assert.AreEqual("127.0.0.1:5353", refused.Target);
    }

    [TestMethod]
    [DataRow("GET", "/.well-known/masque/udp/h/53/", "405")]
    [DataRow("POST", "/.well-known/masque/ip/*/*/", "405")]
    [DataRow("GET", "/", "404")]
    [DataRow("GET", "/.well-known/masque/udp/h/x/", "400")]
    public async Task Request_NotAConnectUdp_IsRefusedAsTheOrderSays(string method, string path, string status)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token);

        client.Send(0, client.Request(method, path), fin: true);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin, Token);

        var response = client.Response(0);
        Assert.AreEqual(status, response.Status);
        Assert.IsEmpty(response.Body);
        Assert.AreEqual(status == "405", response.RegularFields.Contains("allow: CONNECT"));
        Assert.IsEmpty(server.Tunnels, "Only a CONNECT is a tunnel.");
    }

    [TestMethod]
    public async Task Request_PlainConnectWithoutProtocol_Is400()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token);

        client.Send(0, client.Headers((":method", "CONNECT"), (":authority", "127.0.0.1:5353")), fin: true);
        await UnitTestMasque.UntilAsync(client, () => client.Response(0).Fin, Token);

        Assert.AreEqual("400", client.Response(0).Status);
    }

    [TestMethod]
    public async Task Connect_RealPolicy_PublishesLoginJudgedEventsUnderSchemeMasque()
    {
        var events = new RecordingSurlEventPublisher();
        var policy = UnitTestRealAuthentication.ForAlice(events);
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: policy);

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", UnitTestRealAuthentication.RightPassword));

        await UnitTestMasque.UntilAsync(client, () => events.Events.OfType<LoginJudgedEvent>().Any(), Token);

        Assert.AreEqual("200", response.Status);
        var judged = events.Events.OfType<LoginJudgedEvent>().Single();
        Assert.AreEqual("masque", judged.Scheme);
        Assert.AreEqual("alice", judged.Account);
        Assert.IsTrue(judged.IsAccepted);
    }

    [TestMethod]
    public void MasqueApplicationProtocol_NullArguments_Throw()
    {
        var context = new ExchangeContext(1, new ListenUrl("masque", "127.0.0.1", 1), new IPEndPoint(IPAddress.Loopback, 1), new IPEndPoint(IPAddress.Loopback, 2), new RecordingExchangeLog(), TimeProvider.System, CancellationToken.None);
        var policy = new AnonymousAuthenticationPolicy();
        var connector = new InMemoryUdpOriginConnector();

        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueApplicationProtocol(null!, policy, connector, context));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueApplicationProtocol(string.Empty, null!, connector, context));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueApplicationProtocol(string.Empty, policy, null!, context));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueApplicationProtocol(string.Empty, policy, connector, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueApplicationProtocol(string.Empty, policy, connector, context).ServeAsync(null!, CancellationToken.None));
    }

    [TestMethod]
    public async Task RequestStreamHandler_NullStream_Throws()
    {
        var handler = new MasqueRequestStreamHandler(null!);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => handler.ServeRequestStreamAsync(null!, Token));
    }
}
