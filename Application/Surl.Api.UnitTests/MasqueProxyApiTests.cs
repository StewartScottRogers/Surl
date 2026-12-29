using System.Threading.Channels;
using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// An HTTP/3 fetch through the MASQUE proxy to Surl's own HTTP/3 server, both started through <see cref="SurlServer"/> (BL-2801,
/// ADR-0216). The proxy's client side is in memory (a fake datagram flow), as BL-2894 gives it; the HTTP/3 server is on a real
/// loopback socket, because the proxy's UDP flow to its origin is a real one. A second QUIC connection, nested in the CONNECT-UDP
/// tunnel (RFC 9298), reaches the HTTP/3 server and runs the GET.
/// </summary>
[TestClass]
public sealed class MasqueProxyApiTests
{
    // Ends a hang only: a starved machine must never reach it (BL-3073).
    private static readonly TimeSpan EventTimeLimit = TimeSpan.FromMinutes(2);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task StartAsync_AnH3GetNestedInAConnectUdpTunnel_IsAnsweredAndBothInstancesPublishItsEvents()
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(EventTimeLimit);
        var clock = new ManualTimeProvider();
        await using var origin = await StartHttp3ServerAsync(clock, patience.Token);
        await using var stoppingOrigin = new StopsServerByMovingItsClock(origin, clock);
        using var client = new Http3MasqueTunnelClient();
        await using var proxy = await StartProxyAsync(client, clock, patience.Token);
        await using var stoppingProxy = new StopsServerByMovingItsClock(proxy, clock);
        var target = $"127.0.0.1:{origin.BoundUrl.Port}";

        await client.OpenOuterAsync(patience.Token);
        var connect = await client.ConnectUdpAsync("127.0.0.1", origin.BoundUrl.Port, patience.Token);
        await client.OpenInnerAsync(patience.Token);
        client.Inner.Send(0, client.Inner.Request("GET", "/hello.txt"), fin: true);
        await client.PumpUntilAsync(() => client.Inner.HasEnded(0), patience.Token);
        var response = client.Inner.Response(0);
        var opened = (MasqueTunnelEvent)await proxy.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.MasqueTunnel }, EventTimeLimit, patience.Token);
        client.Outer.Reset(0);
        var closed = (MasqueTunnelEvent)await proxy.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.MasqueTunnel, AfterSequence = opened.Sequence }, EventTimeLimit, patience.Token);
        var exchange = await origin.WaitForExchangeAsync(new SurlEventQuery(), EventTimeLimit, patience.Token);

        Assert.AreEqual("200", connect.Status);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("hello", response.BodyText);
        Assert.IsTrue(response.Fin);
        Assert.AreEqual(MasqueTunnelEvent.ConnectUdp, opened.TunnelKind);
        Assert.AreEqual(target, opened.Target);
        Assert.AreEqual(MasqueTunnelEvent.Opened, opened.State);
        Assert.AreEqual(MasqueTunnelEvent.Closed, closed.State);
        Assert.IsGreaterThan(0, closed.DatagramsFromClient, "The inner QUIC datagrams went into the tunnel.");
        Assert.IsGreaterThan(0, closed.DatagramsToClient + closed.BytesToClient, "The origin's answers came back out of it.");
        Assert.AreEqual("https", exchange.Scheme);
        Assert.AreEqual(origin.BoundUrl.Port, exchange.ListenUrl.Port);
    }

    [TestMethod]
    public async Task StartAsync_ConnectUdpToATargetOutsideLoopback_IsRefusedWith403AndProxyStatus()
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(EventTimeLimit);
        var clock = new ManualTimeProvider();
        using var client = new Http3MasqueTunnelClient();
        await using var proxy = await StartProxyAsync(client, clock, patience.Token);
        await using var stoppingProxy = new StopsServerByMovingItsClock(proxy, clock);

        await client.OpenOuterAsync(patience.Token);
        var refusal = await client.ConnectUdpAsync("192.0.2.1", 53, patience.Token);
        var refused = (MasqueTunnelEvent)await proxy.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.MasqueTunnel }, EventTimeLimit, patience.Token);

        Assert.AreEqual("403", refusal.Status);
        CollectionAssert.Contains(refusal.RegularFields, "proxy-status: surl; error=destination_ip_prohibited");
        Assert.AreEqual(MasqueTunnelEvent.Refused, refused.State);
        Assert.AreEqual("192.0.2.1:53", refused.Target);
    }

    private static async Task<SurlServer> StartHttp3ServerAsync(TimeProvider clock, CancellationToken cancellationToken)
    {
        var options = ApiTestSeams.Options("https://127.0.0.1:0");
        options.TimeProvider = clock;
        options.SelfSigned = true;
        options.RecordExchanges = true;
        options.AdditionalArguments.Add("--http3");
        options.Files["hello.txt"] = "hello"u8.ToArray();
        var seams = new ApiTestSeams().Host with { CreateListenerFactory = SurlServerHostSeams.CreateSocketListenerFactory };
        return await SurlServer.StartAsync(options, seams, cancellationToken);
    }

    private static async Task<SurlServer> StartProxyAsync(Http3MasqueTunnelClient client, TimeProvider clock, CancellationToken cancellationToken)
    {
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Outer.Flow);
        var seams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var options = ApiTestSeams.Options("masque://127.0.0.1:0/");
        options.TimeProvider = clock;
        options.AreExtensionsTurnedOn = true;
        options.SelfSigned = true;
        options.RecordExchanges = true;
        return await SurlServer.StartAsync(options, seams.Host, cancellationToken);
    }
}
